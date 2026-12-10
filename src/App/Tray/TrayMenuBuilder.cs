using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Accounts;
using AxoClient.DataModel.Launch;
using AxoClient.DataModel.Social;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Servers.Contract;
using AxoClient.Settings.Contract;
using AxoClient.Social.Contract;
using AxoClient.Updates.Contract;

namespace AxoClient.App.Tray
{
    public sealed class TrayMenuBuilder
    {
        private const int MaxInstances = 6;
        private const int MaxFriends = 8;
        private readonly IAccountManager _accounts;
        private readonly IInstanceManager _instances;
        private readonly ISettingsManager _settings;
        private readonly IGameLauncher _games;
        private readonly ISharedInstanceManager _packs;
        private readonly ISocialManager _social;
        private readonly IChatManager _chat;
        private readonly ILocalServerManager _servers;
        private readonly IUpdateManager _updates;
        private readonly INotificationManager _notifications;
        private readonly PlayerHeads _heads;
        private readonly TrayTheme _theme;
        private readonly IAppLog _appLog;

        public TrayMenuBuilder(
            IAccountManager accounts,
            IInstanceManager instances,
            ISettingsManager settings,
            IGameLauncher games,
            ISharedInstanceManager packs,
            ISocialManager social,
            IChatManager chat,
            ILocalServerManager servers,
            IUpdateManager updates,
            INotificationManager notifications,
            PlayerHeads heads,
            TrayTheme theme,
            IAppLog appLog)
        {
            _accounts = accounts;
            _instances = instances;
            _settings = settings;
            _games = games;
            _packs = packs;
            _social = social;
            _chat = chat;
            _servers = servers;
            _updates = updates;
            _notifications = notifications;
            _heads = heads;
            _theme = theme;
            _appLog = appLog;
        }

        public Action Open { get; set; } = () => { };

        public Action Exit { get; set; } = () => { };

        public Action<string, string?> Navigate { get; set; } = (_, _) => { };

        public Action<string> Join { get; set; } = _ => { };

        public async Task<IReadOnlyList<TrayMenuItem>> Build(CancellationToken cancellationToken)
        {
            var items = new List<TrayMenuItem>();
            items.AddRange(await header());
            await addInstances(items, cancellationToken);
            await addSocial(items);
            await addServers(items, cancellationToken);
            if (_updates.Available is { } update)
            {
                items.Add(new TrayMenuItem
                {
                    Text = $"Update {update.Version} installieren", Icon = TrayIconKind.Update, IconColor = _theme.Green, Run = () => Navigate("update", null)
                });
            }

            items.Add(new TrayMenuItem { Separator = true });
            items.Add(new TrayMenuItem { Text = "AxoClient öffnen", Icon = TrayIconKind.Window, Strong = true, Run = Open });
            items.Add(new TrayMenuItem { Text = "Beenden", Icon = TrayIconKind.Power, Danger = true, Run = Exit });
            while (items[0].Separator)
            {
                items.RemoveAt(0);
            }

            return items;
        }

        private async Task<IEnumerable<TrayMenuItem>> header()
        {
            if (_accounts.Active is not { } account)
            {
                return [];
            }

            var online = account.Type == AccountType.Microsoft && _social.Available;
            var (text, color) = _games.AnyRunning && !_social.Hidden ? ("Im Spiel", _theme.Green)
                : !online ? ("Nicht verbunden", _theme.Muted)
                : _social.Hidden ? ("Unsichtbar", _theme.Muted)
                : ("Online", _theme.Green);
            _ = _heads.Load(account.Uuid, CancellationToken.None);
            return [new TrayMenuItem { Header = true, Text = account.Name, Detail = text, IconColor = color, Image = await _heads.Cached(account.Uuid), Run = Open }];
        }

        private async Task addInstances(List<TrayMenuItem> items, CancellationToken cancellationToken)
        {
            foreach (var running in _games.Running)
            {
                items.Add(new TrayMenuItem
                {
                    Text = running.Name, Detail = "läuft", Icon = TrayIconKind.Dot, IconColor = _theme.Green,
                    Run = () => Navigate("instance", running.InstanceId)
                });
                items.Add(new TrayMenuItem { Text = "Spiel beenden", Icon = TrayIconKind.Stop, Danger = true, Run = () => _ = run("Spiel beenden", () => _games.Stop(running.InstanceId)) });
            }

            var instances = (await _instances.List(cancellationToken)).OrderByDescending(instance => instance.LastPlayed ?? instance.CreatedAt).ToList();
            var last = instances.FirstOrDefault(instance => instance.Id == _settings.State.LastInstance) ?? instances.FirstOrDefault();
            if (last != null && !await _games.IsRunning(last.Id))
            {
                items.Add(new TrayMenuItem
                {
                    Text = last.Name, Detail = last.MinecraftVersion, Icon = TrayIconKind.Play, IconColor = _theme.AccentLight, Strong = true, Run = () => _ = Launch(last.Id)
                });
            }

            var others = await instances.ToAsyncEnumerable().Where(async (DataModel.Instances.InstanceSummary instance, CancellationToken _) => instance.Id != last?.Id && !await _games.IsRunning(instance.Id)).Take(MaxInstances)
                .Select(instance => new TrayMenuItem { Text = instance.Name, Detail = instance.MinecraftVersion, Icon = TrayIconKind.Play, Run = () => _ = Launch(instance.Id) }).ToListAsync();
            if (others.Count > 0)
            {
                items.Add(new TrayMenuItem { Text = "Weitere Instanzen", Icon = TrayIconKind.Grid, Children = others });
            }
        }

        public async Task Launch(string instanceId, QuickPlay? quickPlay = null) => await run("Starten", async () =>
        {
            await _settings.UpdateState(state => { state.LastInstance = instanceId; return Task.CompletedTask; });
            await _packs.EnsureCurrent(instanceId, CancellationToken.None);
            await _games.Launch(instanceId, quickPlay);
        });

        private async Task addSocial(List<TrayMenuItem> items)
        {
            if (!_social.Available || _social.Me == null)
            {
                return;
            }

            items.Add(new TrayMenuItem { Separator = true });
            var unread = _chat.Unread;
            var online = _social.Friends.Where(friend => friend.Relation == Relation.Friends && friend.State != PresenceState.Offline).Take(MaxFriends).ToList();
            foreach (var friend in online)
            {
                _ = _heads.Load(friend.Uuid, CancellationToken.None);
            }

            items.Add(new TrayMenuItem
            {
                Text = "Freunde",
                Icon = TrayIconKind.Friends,
                Detail = online.Count == 0 ? "niemand online" : $"{online.Count} online",
                Children = await online.ToAsyncEnumerable().Select(async (Friend friend, CancellationToken _) => new TrayMenuItem
                {
                    Text = friend.Name,
                    Image = await _heads.Cached(friend.Uuid),
                    Icon = TrayIconKind.Friends,
                    IconColor = friend.State == PresenceState.Ingame ? _theme.Green : _theme.Muted,
                    Detail = friend.Join != null ? "Beitreten" : friend.State == PresenceState.Ingame ? "im Spiel" : "im Launcher",
                    Badge = unread.Friends.GetValueOrDefault(friend.Uuid),
                    Run = friend.Join is { } address ? () => Join(address) : () => Navigate("chat", friend.Uuid)
                }).ToListAsync(),
                Run = () => Navigate("friends", null)
            });
            var messages = unread.Friends.Values.Sum() + unread.Party;
            if (messages > 0)
            {
                items.Add(new TrayMenuItem { Text = "Nachrichten", Icon = TrayIconKind.Chat, Badge = messages, Run = () => Navigate("chat", null) });
            }

            var requests = _social.Friends.Count(friend => friend.Relation == Relation.Incoming) + _social.Inbox.Count;
            if (requests > 0 || _notifications.UnreadCount > 0)
            {
                items.Add(new TrayMenuItem { Text = "Benachrichtigungen", Icon = TrayIconKind.Mail, Badge = _notifications.UnreadCount, Run = () => Navigate("notifications", null) });
            }

            items.Add(new TrayMenuItem
            {
                Text = "Status",
                Icon = TrayIconKind.Eye,
                Detail = _social.Hidden ? "Unsichtbar" : "Online",
                Children =
                [
                    new TrayMenuItem { Text = "Online", Icon = _social.Hidden ? TrayIconKind.None : TrayIconKind.Check, IconColor = _theme.AccentLight, Run = () => _ = run("Status", () => _social.SetHidden(false)) },
                    new TrayMenuItem { Text = "Unsichtbar", Icon = _social.Hidden ? TrayIconKind.Check : TrayIconKind.None, IconColor = _theme.AccentLight, Run = () => _ = run("Status", () => _social.SetHidden(true)) }
                ]
            });
        }

        private async Task addServers(List<TrayMenuItem> items, CancellationToken cancellationToken)
        {
            if (!_servers.AnyRunning)
            {
                return;
            }

            items.Add(new TrayMenuItem { Separator = true });
            foreach (var server in (await _servers.List(cancellationToken)).Where(server => server.Running))
            {
                items.Add(new TrayMenuItem
                {
                    Text = server.Name,
                    Detail = $"{server.OnlinePlayers} / {server.MaxPlayers}",
                    Icon = TrayIconKind.Server,
                    IconColor = _theme.Green,
                    Children =
                    [
                        new TrayMenuItem { Text = "Anzeigen", Icon = TrayIconKind.Window, Run = () => Navigate("servers", server.Id) },
                        new TrayMenuItem { Text = "Server stoppen", Icon = TrayIconKind.Stop, Danger = true, Run = () => _ = run("Server stoppen", () => _servers.Stop(server.Id)) }
                    ]
                });
            }
        }

        private Task run(string what, Func<Task> work)
        {
            _ = Task.Run(async () =>
        {
            try
            {
                await work();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _appLog.Warn($"Menü im Infobereich: {what}", exception);
            }
        });
            return Task.CompletedTask;
        }
    }
}
