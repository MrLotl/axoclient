using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.DataModel.Settings;
using AxoClient.DataModel.Social;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Settings.Contract;
using AxoClient.Skins.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>
    /// Freunde und Status. Ein <c>GET /v2/sync</c> alle 30–60 Sekunden statt vieler Einzelabfragen, danach der Heartbeat.
    /// Ist der Service nicht erreichbar, heißt es "nicht verfügbar" und es wird später erneut versucht, ohne Dialog.
    /// </summary>
    public sealed class SocialService : IGameLaunchHook, ISocialService
    {
        private readonly IOnlineClient _client;
        private readonly INotificationManager _notifications;
        private readonly ISettingsService _settings;
        private readonly IGameLauncher _games;
        private readonly IInstanceManager _instances;
        private readonly IServerListManager _serverLists;
        private readonly IEventHub _events;
        private readonly ITextHelper _textHelper;
        private readonly IAppLog _appLog;
        private readonly IServerPing _serverPing;
        private readonly IUuidHelper _uuidHelper;
        private readonly IPushChannel _push;
        private readonly IAccountManager _accounts;
        private readonly IMojangApi _mojang;

        // Mit Push-Kanal kommt alles Neue von selbst; ohne wird nachgefragt, im Hintergrund seltener
        private readonly TimeSpan _pushInterval = TimeSpan.FromMinutes(5);
        private readonly TimeSpan _interval = TimeSpan.FromMinutes(1);
        private readonly TimeSpan _backgroundInterval = TimeSpan.FromMinutes(2);
        private readonly SemaphoreSlim _wake = new(0, 1);
        private readonly SemaphoreSlim _syncLock = new(1, 1);
        private readonly Dictionary<string, PresenceUpdate> _duringSync = [];
        private string? _account;
        private string? _renamed;
        private readonly HashSet<string> _onServerNotified = [];
        private Dictionary<string, Friend> _friends = new();
        private CancellationTokenSource? _loop;
        private PresenceState _state = PresenceState.Launcher;
        private long _since = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        private string? _join;
        private string? _activeInstance;

        public event Func<ServiceNotification, Task>? RemoteNotification;

        public event Action<SyncResponse>? Synced;

        public event Action? Reset;

        public SocialService(
            IOnlineClient client,
            INotificationManager notifications,
            ISettingsService settings,
            IGameLauncher games,
            IInstanceManager instances,
            IServerListManager serverLists,
            IEventHub events,
            ITextHelper textHelper,
            IAppLog appLog,
            IServerPing serverPing,
            IUuidHelper uuidHelper,
            IPushChannel push,
            IAccountManager accounts,
            IMojangApi mojang)
        {
            _push = push;
            _accounts = accounts;
            _mojang = mojang;
            push.SyncRequested += wake;
            push.PresenceChanged += onPresence;
            // Verbindung neu oder weg: gleich melden, wie lange der Status gilt, und Verpasstes holen
            push.ConnectionChanged += wake;
            _client = client;
            _notifications = notifications;
            _settings = settings;
            _games = games;
            _instances = instances;
            _serverLists = serverLists;
            _events = events;
            _textHelper = textHelper;
            _appLog = appLog;
            _serverPing = serverPing;
            _uuidHelper = uuidHelper;
        }

        public Me? Me { get; private set; }
        public IReadOnlyList<Friend> Friends => _friends.Values.OrderBy(value => value.Relation).ThenByDescending(value => value.State)
            .ThenBy(friend => friend.Name, StringComparer.OrdinalIgnoreCase).ToList();
        public IReadOnlyList<InboxItem> Inbox { get; private set; } = [];

        /// <summary>Zuletzt geladene Blockliste (leer, bis <see cref="LoadBlocked"/> lief).</summary>
        public IReadOnlyList<BlockedPlayer> Blocked { get; private set; } = [];
        public bool Available => _client.Available && _client.CanUse;
        public bool Hidden => !_settings.Current.Social.ShowOnline;

        public void Start()
        {
            Stop();
            // Anderes Konto: nichts vom vorigen stehen lassen
            var account = _client.CanUse ? _accounts.Active?.Uuid : null;
            if (account != _account)
            {
                _account = account;
                _renamed = null;
                forget();
            }

            _loop = new CancellationTokenSource();
            _push.Start();
            _ = loop(_loop.Token);
        }

        public void Stop()
        {
            _push.Stop();
            _loop?.Cancel();
            _loop = null;
        }

        public async Task GoOffline(CancellationToken cancellationToken)
        {
            Stop();
            if (!Available || Me == null)
            {
                return;
            }

            try
            {
                await _client.Send(HttpMethod.Put, "/status", new { state = "offline" }, cancellationToken);
            }
            catch (Exception exception) when (exception is AxoException or OperationCanceledException)
            {
                // Der Dienst merkt es auch am Ende der Push-Verbindung
            }
        }

        public async Task SetHidden(bool hidden)
        {
            await _settings.Update(settings => settings.Social.ShowOnline = !hidden);
            wake();
        }

        private void forget()
        {
            Me = null;
            _friends = new();
            Inbox = [];
            Blocked = [];
            _notifications.ClearRemote();
            Reset?.Invoke();
            publish(available: false);
        }

        private void publish(bool available) =>
            _events.Publish("social.changed", new { friends = Friends, inbox = Inbox, me = Me, available, hidden = Hidden });

        /// <summary>Den nächsten Abgleich vorziehen. Mehrere Anlässe kurz hintereinander ergeben einen.</summary>
        private void wake()
        {
            try
            {
                if (_wake.CurrentCount == 0)
                {
                    _wake.Release();
                }
            }
            catch (SemaphoreFullException)
            {
                // Gleichzeitig von woanders geweckt
            }
        }

        /// <summary>Statusänderung eines Freundes über den Push-Kanal, ohne neuen Abgleich.</summary>
        private void onPresence(PresenceUpdate update)
        {
            // Läuft gerade ein Abgleich, kann seine Antwort älter sein als diese Meldung: danach noch einmal anwenden
            lock (_duringSync)
            {
                _duringSync[update.Uuid] = update;
            }

            var previous = _friends;
            if (apply(update))
            {
                detectLocalNotifications(previous);
                publish(available: true);
            }
        }

        private bool apply(PresenceUpdate update)
        {
            var friends = _friends;
            if (!friends.TryGetValue(update.Uuid, out var friend) || friend.Relation != Relation.Friends)
            {
                return false;
            }

            _friends = new Dictionary<string, Friend>(friends)
            {
                [update.Uuid] = friend with { State = update.State, Since = update.Since, Join = update.Join }
            };
            return true;
        }

        /// <summary>Sofort synchronisieren (z. B. nach dem Senden einer Anfrage).</summary>
        public async Task SyncNow(CancellationToken cancellationToken = default)
        {
            if (!_client.CanUse)
            {
                return;
            }

            await _syncLock.WaitAsync(cancellationToken);
            try
            {
                var account = _accounts.Active?.Uuid;
                lock (_duringSync)
                {
                    _duringSync.Clear();
                }

                var sync = await _client.Send<SyncResponse>(HttpMethod.Post, "/sync", new { status = status() }, cancellationToken);
                // Währenddessen das Konto gewechselt: die Antwort gehört nicht mehr hierher
                if (sync == null || account != _accounts.Active?.Uuid)
                {
                    return;
                }

                Me = sync.Me;
                var previous = _friends;
                _friends = sync.Friends.ToDictionary(friend => friend.Uuid);
                lock (_duringSync)
                {
                    foreach (var update in _duringSync.Values)
                    {
                        apply(update);
                    }
                }

                Inbox = sync.Inbox;
                _notifications.ApplyRemote(sync.Notifications);
                foreach (var notification in _notifications.TakeUnprocessed(sync.Me.Uuid, sync.Notifications))
                {
                    await raise(notification);
                }

                detectLocalNotifications(previous);
                Synced?.Invoke(sync);
                publish(available: true);
                refreshName(sync.Me);
            }
            finally
            {
                _syncLock.Release();
            }
        }

        private async Task raise(ServiceNotification notification)
        {
            foreach (var handler in RemoteNotification?.GetInvocationList().Cast<Func<ServiceNotification, Task>>() ?? [])
            {
                await handler(notification);
            }
        }

        /// <summary>Nach einer Umbenennung kennt der Dienst noch den alten Namen: einmal neu anmelden.</summary>
        private void refreshName(Me me)
        {
            if (_accounts.Active is { } account && account.Name != me.Name && _renamed != account.Name)
            {
                _renamed = account.Name;
                _client.ForgetToken();
                wake();
            }
        }

        private async Task loop(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await SyncNow(cancellationToken);
                }
                catch (AxoException exception) when (exception.Code is "service.unavailable" or "service.notSignedIn" or "service.banned")
                {
                    _events.Publish("social.changed", new { friends = Array.Empty<Friend>(), inbox = Array.Empty<InboxItem>(), me = (Me?)null, available = false, hidden = Hidden });
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _appLog.Warn("Abgleich mit dem Online-Service fehlgeschlagen", exception);
                }
                try
                {
                    if (await _wake.WaitAsync(nextInterval(), cancellationToken))
                    {
                        // Kurz sammeln: oft kommen mehrere Meldungen auf einmal
                        await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken);
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private TimeSpan nextInterval() =>
            _push.Connected ? _pushInterval
            : _state != PresenceState.Ingame && _notifications.IsInBackground() ? _backgroundInterval
            : _interval;

        /// <summary>Eigener Status für den Dienst. <c>ttl</c>: so viele Sekunden gilt er ohne neue Meldung.</summary>
        private object status()
        {
            var social = _settings.Current.Social;
            var ttl = _push.Connected ? (int)(_pushInterval * 2.6).TotalSeconds : 150;
            return social.ShowOnline
                ? new
                {
                    state = _state.ToString().ToLowerInvariant(),
                    since = (long?)_since,
                    join = social.AllowJoin && !_settings.Current.Integrations.StreamerMode ? _join : null,
                    ttl
                }
                : new { state = "offline", since = (long?)null, join = (string?)null, ttl };
        }

        private Task heartbeat(CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Put, "/status", status(), cancellationToken);

        /// <summary>Wo man gerade spielt (Server-Adresse oder e4mc-Adresse der offenen Welt), damit Freunde nachjoinen können.</summary>
        public void SetJoinAddress(string? address)
        {
            _join = address != null && _serverPing.IsValidAddress(address) ? address : null;
            _ = heartbeatSafe();
        }

        void IGameLaunchHook.OnStarted(LaunchContext context, RunningProcess process)
        {
            _state = PresenceState.Ingame;
            _since = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _activeInstance = context.Instance.Id;
            _join = context.QuickPlay?.Server;
            _onServerNotified.Clear();
            _ = heartbeatSafe();
        }

        void IGameLaunchHook.OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
            if (_games.AnyRunning)
            {
                return;
            }

            _state = PresenceState.Launcher;
            _since = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _join = null;
            _ = heartbeatSafe();
        }

        private async Task heartbeatSafe()
        {
            try
            {
                if (_client.CanUse)
                {
                    await heartbeat(CancellationToken.None);
                }
            }
            catch (Exception exception) when (exception is AxoException or OperationCanceledException)
            {
            }
        }

        /// <summary>"Freund ist online" und "Freund spielt auf einem deiner Server" entstehen lokal aus dem Status.</summary>
        private void detectLocalNotifications(Dictionary<string, Friend> previous)
        {
            var scope = _settings.Current.Notifications.FriendOnServerScope;
            HashSet<string>? myServers = null;
            foreach (var friend in _friends.Values.Where(value => value.Relation == Relation.Friends))
            {
                previous.TryGetValue(friend.Uuid, out var before);
                if (before != null && before.State == PresenceState.Offline && friend.State != PresenceState.Offline)
                {
                    _notifications.Add("friendOnline", new TextRef("notifications.friendOnline", ("name", friend.Name)),
                        new() { ["uuid"] = friend.Uuid }, $"online:{friend.Uuid}");
                }

                if (friend.Join == null || friend.State != PresenceState.Ingame)
                {
                    continue;
                }

                myServers ??= collectServers(scope);
                var normalized = _serverPing.Normalize(friend.Join);
                if (myServers.Contains(normalized) && _onServerNotified.Add($"{friend.Uuid}|{normalized}"))
                {
                    _notifications.Add("friendOnServer", new TextRef("notifications.friendOnServer", ("name", friend.Name), ("server", friend.Join)),
                        new() { ["uuid"] = friend.Uuid, ["address"] = friend.Join });
                }

                if (friend.Join.Contains(".e4mc.link", StringComparison.OrdinalIgnoreCase) && before?.Join != friend.Join)
                {
                    _notifications.Add("friendOpenWorld", new TextRef("notifications.friendOpenWorld", ("name", friend.Name)),
                        new() { ["uuid"] = friend.Uuid, ["address"] = friend.Join });
                }
            }
        }

        private HashSet<string> collectServers(FriendOnServerScope scope)
        {
            var result = new HashSet<string>();
            try
            {
                IReadOnlyList<string> ids = scope == FriendOnServerScope.All
                    ? _instances.Ids()
                    : _activeInstance != null ? [_activeInstance] : _settings.State.LastInstance is { } last ? [last] : [];
                foreach (var id in ids)
                {
                    result.UnionWith(_serverLists.NormalizedAddresses(id));
                }
            }
            catch (Exception exception) when (exception is IOException or AxoException)
            {
            }
            return result;
        }

        // ---- Freunde ----

        public async Task SendRequest(string name, CancellationToken cancellationToken)
        {
            var cleanName = _textHelper.Clean(name, 16);
            // Namen löst Mojang auf: so landet die Anfrage auch nach Umbenennungen bei der richtigen Person
            (string Uuid, string Name)? player = null;
            try
            {
                player = await _mojang.LookUp(cleanName, cancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or AxoException)
            {
                _appLog.Info($"Spielername nicht bei Mojang nachgeschlagen: {exception.Message}");
            }

            await _client.Send(HttpMethod.Post, "/friends/requests",
                player is { } found ? new { uuid = _uuidHelper.RequireUuid(found.Uuid) } : (object)new { name = cleanName }, cancellationToken);
            await SyncNow(cancellationToken);
        }

        public async Task<FriendProfile> Profile(string uuid, CancellationToken cancellationToken) =>
            await _client.Send<FriendProfile>(HttpMethod.Get, $"/friends/{_uuidHelper.RequireUuid(uuid)}/profile", cancellationToken: cancellationToken)
            ?? throw new AxoException("service.error");

        public async Task Accept(string uuid, CancellationToken cancellationToken)
        {
            await _client.Send(HttpMethod.Post, $"/friends/{_uuidHelper.RequireUuid(uuid)}", cancellationToken: cancellationToken);
            await SyncNow(cancellationToken);
        }

        /// <summary>Anfrage zurückziehen oder ablehnen.</summary>
        public async Task Decline(string uuid, CancellationToken cancellationToken)
        {
            await _client.Send(HttpMethod.Delete, $"/friends/requests/{_uuidHelper.RequireUuid(uuid)}", cancellationToken: cancellationToken);
            await SyncNow(cancellationToken);
        }

        public async Task Remove(string uuid, CancellationToken cancellationToken)
        {
            await _client.Send(HttpMethod.Delete, $"/friends/{_uuidHelper.RequireUuid(uuid)}", cancellationToken: cancellationToken);
            await SyncNow(cancellationToken);
        }

        public async Task Block(string uuid, bool block, CancellationToken cancellationToken)
        {
            await _client.Send(block ? HttpMethod.Post : HttpMethod.Delete, $"/blocks/{_uuidHelper.RequireUuid(uuid)}", cancellationToken: cancellationToken);
            try
            {
                await LoadBlocked(cancellationToken);
            }
            catch (Exception exception) when (exception is AxoException or HttpRequestException or IOException)
            {
                // Blockieren hat geklappt; die Liste kommt beim nächsten Öffnen
                _appLog.Info($"Blockliste nicht geladen: {exception.Message}");
            }
            await SyncNow(cancellationToken);
        }

        /// <summary>Eigene Blockliste vom Service holen; meldet sie als <c>social.blocked</c>.</summary>
        public async Task<IReadOnlyList<BlockedPlayer>> LoadBlocked(CancellationToken cancellationToken)
        {
            var response = await _client.Send<BlocksResponse>(HttpMethod.Get, "/blocks", cancellationToken: cancellationToken);
            Blocked = response?.Blocks ?? [];
            _events.Publish("social.blocked", Blocked);
            return Blocked;
        }

        public async Task MarkNotificationsRead(CancellationToken cancellationToken)
        {
            _notifications.MarkAllRead();
            if (_client.CanUse && _client.Available)
            {
                await _client.Send(HttpMethod.Post, "/notifications/read", new { all = true }, cancellationToken);
            }
        }

        public async Task DeleteAccount(CancellationToken cancellationToken)
        {
            Stop();
            await _client.Send(HttpMethod.Delete, "/me", cancellationToken: cancellationToken);
            _client.ForgetToken();
            forget();
        }
    }
}
