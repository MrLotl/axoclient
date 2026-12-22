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
    public sealed class SocialManager : IGameLaunchHook, ISocialManager
    {
        private readonly IOnlineClient _client;
        private readonly INotificationManager _notifications;
        private readonly ISettingsManager _settings;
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

        public SocialManager(
            IOnlineClient client,
            INotificationManager notifications,
            ISettingsManager settings,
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

        public IReadOnlyList<BlockedPlayer> Blocked { get; private set; } = [];
        public bool Available => _client.Available && _client.CanUse;
        public bool Hidden => !_settings.Current.Social.ShowOnline;

        public async Task Start()
        {
            await Stop();
            var account = _client.CanUse ? _accounts.Active?.Uuid : null;
            if (account != _account)
            {
                _account = account;
                _renamed = null;
                await forget();
            }

            _loop = new CancellationTokenSource();
            await _push.Start();
            _ = loop(_loop.Token);
        }

        public async Task Stop()
        {
            await _push.Stop();
            if (_loop != null)
            {
                await _loop.CancelAsync();
            }
            _loop = null;
        }

        public async Task GoOffline(CancellationToken cancellationToken)
        {
            await Stop();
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
            }
        }

        public async Task SetHidden(bool hidden)
        {
            await _settings.Update(settings => { settings.Social.ShowOnline = !hidden; return Task.CompletedTask; });
            wake();
        }

        private async Task forget()
        {
            Me = null;
            _friends = new();
            Inbox = [];
            Blocked = [];
            await _notifications.ClearRemote();
            Reset?.Invoke();
            await publish(available: false);
        }

        private Task publish(bool available)
        {
            _events.Publish("social.changed", new { friends = Friends, inbox = Inbox, me = Me, available, hidden = Hidden });
            return Task.CompletedTask;
        }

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
            }
        }

        private void onPresence(PresenceUpdate update)
        {
            _ = handle();

            async Task handle()
            {
                lock (_duringSync)
                {
                    _duringSync[update.Uuid] = update;
                }

                var previous = _friends;
                if (await apply(update))
                {
                    await detectLocalNotifications(previous);
                    await publish(available: true);
                }
            }
        }

        private Task<bool> apply(PresenceUpdate update)
        {
            var friends = _friends;
            if (!friends.TryGetValue(update.Uuid, out var friend) || friend.Relation != Relation.Friends)
            {
                return Task.FromResult(false);
            }

            _friends = new Dictionary<string, Friend>(friends)
            {
                [update.Uuid] = friend with { State = update.State, Since = update.Since, Join = update.Join }
            };
            return Task.FromResult(true);
        }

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

                var sync = await _client.Send<SyncResponse>(HttpMethod.Post, "/sync", new { status = await status() }, cancellationToken);
                if (sync == null || account != _accounts.Active?.Uuid)
                {
                    return;
                }

                Me = sync.Me;
                var previous = _friends;
                _friends = sync.Friends.ToDictionary(friend => friend.Uuid);
                List<PresenceUpdate> pending;
                lock (_duringSync)
                {
                    pending = [.. _duringSync.Values];
                }

                foreach (var update in pending)
                {
                    await apply(update);
                }

                Inbox = sync.Inbox;
                await _notifications.ApplyRemote(sync.Notifications);
                foreach (var notification in await _notifications.TakeUnprocessed(sync.Me.Uuid, sync.Notifications))
                {
                    await raise(notification);
                }

                await detectLocalNotifications(previous);
                Synced?.Invoke(sync);
                await publish(available: true);
                await refreshName(sync.Me);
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

        private async Task refreshName(Me me)
        {
            if (_accounts.Active is { } account && account.Name != me.Name && _renamed != account.Name)
            {
                _renamed = account.Name;
                await _client.ForgetToken();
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
                    if (await _wake.WaitAsync(await nextInterval(), cancellationToken))
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken);
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private Task<TimeSpan> nextInterval() =>
            Task.FromResult(_push.Connected ? _pushInterval
            : _state != PresenceState.Ingame && _notifications.IsInBackground() ? _backgroundInterval
            : _interval);

        private Task<object> status()
        {
            var social = _settings.Current.Social;
            var ttl = _push.Connected ? (int)(_pushInterval * 2.6).TotalSeconds : 150;
            return Task.FromResult<object>(social.ShowOnline
                ? new
                {
                    state = _state.ToString().ToLowerInvariant(),
                    since = (long?)_since,
                    join = social.AllowJoin && !_settings.Current.Integrations.StreamerMode ? _join : null,
                    ttl
                }
                : new { state = "offline", since = (long?)null, join = (string?)null, ttl });
        }

        private async Task heartbeat(CancellationToken cancellationToken) =>
            await _client.Send(HttpMethod.Put, "/status", await status(), cancellationToken);

        // async ohne await ist Absicht: Der Auslöser wartet nicht, Fehler sollen ihn nicht treffen.
        public async Task SetJoinAddress(string? address)
        {
            _join = address != null && _serverPing.IsValidAddress(address) ? address : null;
            _ = heartbeatSafe();
        }

        Task IGameLaunchHook.OnStarted(LaunchContext context, RunningProcess process)
        {
            _state = PresenceState.Ingame;
            _since = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _activeInstance = context.Instance.Id;
            _join = context.QuickPlay?.Server;
            _onServerNotified.Clear();
            _ = heartbeatSafe();
            return Task.CompletedTask;
        }

        Task IGameLaunchHook.OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
            if (_games.AnyRunning)
            {
                return Task.CompletedTask;
            }

            _state = PresenceState.Launcher;
            _since = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _join = null;
            _ = heartbeatSafe();
            return Task.CompletedTask;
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

        private async Task detectLocalNotifications(Dictionary<string, Friend> previous)
        {
            var scope = _settings.Current.Notifications.FriendOnServerScope;
            HashSet<string>? myServers = null;
            foreach (var friend in _friends.Values.Where(value => value.Relation == Relation.Friends))
            {
                previous.TryGetValue(friend.Uuid, out var before);
                if (before != null && before.State == PresenceState.Offline && friend.State != PresenceState.Offline)
                {
                    await _notifications.Add("friendOnline", new TextRef("notifications.friendOnline", ("name", friend.Name)),
                        new() { ["uuid"] = friend.Uuid }, $"online:{friend.Uuid}");
                }

                if (friend.Join == null || friend.State != PresenceState.Ingame)
                {
                    continue;
                }

                myServers ??= await collectServers(scope);
                var normalized = _serverPing.Normalize(friend.Join);
                if (myServers.Contains(normalized) && _onServerNotified.Add($"{friend.Uuid}|{normalized}"))
                {
                    await _notifications.Add("friendOnServer", new TextRef("notifications.friendOnServer", ("name", friend.Name), ("server", friend.Join)),
                        new() { ["uuid"] = friend.Uuid, ["address"] = friend.Join });
                }

                if (friend.Join.Contains(".e4mc.link", StringComparison.OrdinalIgnoreCase) && before?.Join != friend.Join)
                {
                    await _notifications.Add("friendOpenWorld", new TextRef("notifications.friendOpenWorld", ("name", friend.Name)),
                        new() { ["uuid"] = friend.Uuid, ["address"] = friend.Join });
                }
            }
        }

        private async Task<HashSet<string>> collectServers(FriendOnServerScope scope)
        {
            var result = new HashSet<string>();
            try
            {
                IReadOnlyList<string> ids = scope == FriendOnServerScope.All
                    ? _instances.Ids()
                    : _activeInstance != null ? [_activeInstance] : _settings.State.LastInstance is { } last ? [last] : [];
                foreach (var id in ids)
                {
                    result.UnionWith(await _serverLists.NormalizedAddresses(id));
                }
            }
            catch (Exception exception) when (exception is IOException or AxoException)
            {
            }
            return result;
        }

        public async Task SendRequest(string name, CancellationToken cancellationToken)
        {
            var cleanName = _textHelper.Clean(name, 16);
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
                _appLog.Info($"Blockliste nicht geladen: {exception.Message}");
            }
            await SyncNow(cancellationToken);
        }

        public async Task<IReadOnlyList<BlockedPlayer>> LoadBlocked(CancellationToken cancellationToken)
        {
            var response = await _client.Send<BlocksResponse>(HttpMethod.Get, "/blocks", cancellationToken: cancellationToken);
            Blocked = response?.Blocks ?? [];
            _events.Publish("social.blocked", Blocked);
            return Blocked;
        }

        public async Task MarkNotificationsRead(CancellationToken cancellationToken)
        {
            await _notifications.MarkAllRead();
            if (_client.CanUse && _client.Available)
            {
                await _client.Send(HttpMethod.Post, "/notifications/read", new { all = true }, cancellationToken);
            }
        }

        public async Task DeleteAccount(CancellationToken cancellationToken)
        {
            await Stop();
            await _client.Send(HttpMethod.Delete, "/me", cancellationToken: cancellationToken);
            await _client.ForgetToken();
            await forget();
        }
    }
}
