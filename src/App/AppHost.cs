using System.Text.Json;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Social;
using AxoClient.Instances.Contract;
using AxoClient.Integrations.Contract;
using AxoClient.Remote.Tunnels;
using AxoClient.Settings.Contract;
using AxoClient.Social.Contract;
using AxoClient.Updates.Contract;

namespace AxoClient.App
{
    public sealed class AppHost : IAsyncDisposable
    {
        private readonly AppPaths _paths;
        private readonly IEventHub _events;
        private readonly ISettingsManager _settings;
        private readonly IAccountManager _accounts;
        private readonly IDiscordIntegration _discord;
        private readonly IAxoModBridge _bridge;
        private readonly IIngameLink _ingame;
        private readonly ISocialManager _social;
        private readonly IUpdateManager _launcherUpdates;
        private readonly IInstanceManager _instances;
        private readonly IUpdateScanner _updates;
        private readonly INotificationManager _notifications;
        private readonly IModrinthProvider _modrinth;
        private readonly IAxoCapeManager _axoCapes;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;
        private readonly ISystemInfo _systemInfo;
        private readonly IRemoteHosts _remoteHosts;
        private readonly IServerNames _serverNames;
        private readonly TunnelHosts _tunnels;

        public AppHost(AppPaths paths, IEventHub events, ISettingsManager settings, IAccountManager accounts, IDiscordIntegration discord,
            IAxoModBridge bridge, IIngameLink ingame, ISocialManager social, IUpdateManager launcherUpdates, IInstanceManager instances,
            IUpdateScanner updates, INotificationManager notifications, IModrinthProvider modrinth, IAxoCapeManager axoCapes,
            IGameActivity playActivity, ILiveChannel live, SocialHookProxy socialHook, IJsonHelper jsonHelper, IAppLog appLog,
            ISystemInfo systemInfo, IRemoteHosts remoteHosts, IServerNames serverNames, TunnelHosts tunnels)
        {
            _paths = paths;
            _events = events;
            _settings = settings;
            _accounts = accounts;
            _discord = discord;
            _bridge = bridge;
            _ingame = ingame;
            _social = social;
            _launcherUpdates = launcherUpdates;
            _instances = instances;
            _updates = updates;
            _notifications = notifications;
            _modrinth = modrinth;
            _axoCapes = axoCapes;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
            _systemInfo = systemInfo;
            _remoteHosts = remoteHosts;
            _serverNames = serverNames;
            _tunnels = tunnels;

            socialHook.Target = social;
            playActivity.JoinAddressChanged += address => _ = social.SetJoinAddress(address);
            axoCapes.ActiveChanged += (uuid, cape) => _ = bridge.Send(null, "cape", new { uuid, cape });
            social.RemoteNotification += applyCapeReview;
            playActivity.JoinAddressChanged += address => _ = live.SetServer(address);
            events.Published += onEvent;
        }

        public async Task Start()
        {
            await _settings.Load();
            await _accounts.Load();
            await _notifications.Load();
            await _discord.Start();
            await _bridge.Start();
            await _ingame.Start();
            await _social.Start();
            await _remoteHosts.Start();
            await _serverNames.Start();
            await _tunnels.Start();
            await _launcherUpdates.StartBackgroundChecks();
            _ = dailyModUpdateCheck();
            _ = watchDiskSpace();
        }

        public async ValueTask DisposeAsync()
        {
            _tunnels.Dispose();
            await TunnelLibrary.Shutdown();
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1.5)))
            {
                await _social.GoOffline(timeout.Token);
            }

            await _launcherUpdates.ApplyOnExitIfReady();
            _discord.Dispose();
            await _bridge.DisposeAsync();
        }

        private void onEvent(string type, object? data)
        {
            _ = handle();

            async Task handle()
            {
                if (type != "notify" || data == null)
                {
                    return;
                }
                try
                {
                    var json = JsonSerializer.SerializeToElement(data, _jsonHelper.Options);
                    var kind = json.GetProperty("type").GetString() ?? "hint";
                    var text = JsonSerializer.Deserialize<TextRef>(json.GetProperty("text").GetRawText(), _jsonHelper.Options)!;
                    if (kind == "hint")
                    {
                        _events.Publish("toast", new { text });
                        return;
                    }
                    await _notifications.Add(kind, text);
                }
                catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
                {
                    _appLog.Warn("Benachrichtigung konnte nicht gelesen werden", exception);
                }
            }
        }

        private async Task applyCapeReview(ServiceNotification notification)
        {
            if (notification.Kind != "capeReview" || notification.Data == null)
            {
                return;
            }
            try
            {
                var data = JsonSerializer.SerializeToElement(notification.Data, _jsonHelper.Options);
                var localId = data.TryGetProperty("localId", out var localIdElement) ? localIdElement.GetString() : null;
                var approved = data.TryGetProperty("approved", out var approvedElement) && approvedElement.ValueKind == JsonValueKind.True;
                var reason = data.TryGetProperty("reason", out var reasonElement) && reasonElement.ValueKind == JsonValueKind.String ? reasonElement.GetString() : null;
                if (localId != null)
                {
                    await _axoCapes.ApplyReview(localId, approved, reason, CancellationToken.None);
                }
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or IOException or AxoException)
            {
                _appLog.Warn("Cape-Prüfung konnte nicht übernommen werden", exception);
            }
        }

        private async Task dailyModUpdateCheck()
        {
            await Task.Delay(TimeSpan.FromMinutes(2));
            while (true)
            {
                try
                {
                    foreach (var instance in await _instances.LoadAll())
                    {
                        await checkUpdates(instance);
                    }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    _appLog.Warn("Tägliche Update-Prüfung fehlgeschlagen", exception);
                }
                await Task.Delay(TimeSpan.FromHours(24));
            }
        }

        private async Task checkUpdates(Instance instance)
        {
            var updates = await _updates.Scan(instance.Id, CancellationToken.None);
            if (updates.Count > 0)
            {
                await _notifications.Add("modUpdates", new TextRef("notifications.modUpdates", ("count", updates.Count), ("instance", instance.Name)),
                    new() { ["instanceId"] = instance.Id }, $"modUpdates:{instance.Id}");
            }
            if (instance.Origin is { Type: OriginType.Modpack, Source: "modrinth", ProjectId: { } processId, VersionId: { } vid })
            {
                var latest = (await _modrinth.GetVersions(processId, null, null, ProjectKind.Modpack, CancellationToken.None)).FirstOrDefault();
                if (latest != null && latest.Id != vid)
                {
                    await _notifications.Add("modpackUpdates", new TextRef("notifications.modpackUpdate", ("instance", instance.Name),
                        ("version", latest.VersionNumber)), new() { ["instanceId"] = instance.Id }, $"modpack:{instance.Id}");
                }
            }
        }

        private async Task watchDiskSpace()
        {
            DateTimeOffset? lastWarning = null;
            while (true)
            {
                var free = await _systemInfo.FreeDiskBytes(_paths.Root);
                if (free >= 5L * 1024 * 1024 * 1024)
                {
                    lastWarning = null;
                }
                else if (lastWarning == null || DateTimeOffset.Now - lastWarning > TimeSpan.FromHours(24))
                {
                    lastWarning = DateTimeOffset.Now;
                    await _notifications.Add("lowDiskSpace", new TextRef("notifications.lowDiskSpace", ("freeGb", free / 1024 / 1024 / 1024)),
                        dedupeKey: "lowDisk");
                }
                await Task.Delay(TimeSpan.FromHours(1));
            }
        }
    }
}
