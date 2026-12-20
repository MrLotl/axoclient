using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.Instances.Contract;
using AxoClient.Integrations.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Settings.Contract;

namespace AxoClient.Integrations
{
    public sealed partial class GameActivity : IGameLaunchHook, IGameActivity
    {
        private readonly ISettingsManager _settings;
        private readonly ITunnelProxy _tunnels;
        private string? _server;
        private string? _relay;

        public string? JoinAddress => _server ?? _relay;
        public string? InstanceName { get; private set; }
        public string? Minecraft { get; private set; }
        public DateTimeOffset? StartedAt { get; private set; }

        public event Action<string?>? JoinAddressChanged;
        public event Action? Changed;

        public GameActivity(ISettingsManager settings, ITunnelProxy tunnels)
        {
            _settings = settings;
            _tunnels = tunnels;
        }

        async Task IGameLaunchHook.OnStarted(LaunchContext context, RunningProcess process)
        {
            _server = context.QuickPlay?.Server;
            _relay = null;
            InstanceName = context.Instance.Name;
            Minecraft = context.Instance.Minecraft.Version;
            StartedAt = DateTimeOffset.Now;
            process.LineReceived += onLine;
            await raise();
        }

        async Task IGameLaunchHook.OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
            process.LineReceived -= onLine;
            _server = null;
            _relay = null;
            InstanceName = null;
            StartedAt = null;
            await raise();
        }

        private void onLine(LogLine line)
        {
            _ = handle();

            async Task handle()
            {
                var text = line.Text;
                if (connecting().Match(text) is { Success: true } connect)
                {
                    var port = int.TryParse(connect.Groups[2].Value, out var parsed) ? parsed : 25565;
                    _server = _tunnels.Original(port == 25565 ? connect.Groups[1].Value : $"{connect.Groups[1].Value}:{port}");
                    await raise();
                }
                else if (text.Contains("Disconnecting from server", StringComparison.Ordinal) || text.Contains("Stopping singleplayer server")
                         || text.Contains("[CHAT] Disconnected", StringComparison.Ordinal))
                {
                    if (_server != null || _relay != null)
                    {
                        _server = null;
                        _relay = null;
                        await raise();
                    }
                }
                else if (_settings.Current.Integrations.FriendJoinRelay && domainAssigned().Match(text) is { Success: true } relay)
                {
                    _relay = relay.Groups[1].Value;
                    await raise();
                }
            }
        }

        private Task raise()
        {
            JoinAddressChanged?.Invoke(JoinAddress);
            Changed?.Invoke();
            return Task.CompletedTask;
        }

        [GeneratedRegex(@"Connecting to ([A-Za-z0-9.\-]+), (\d{1,5})")]
        private partial Regex connecting();

        [GeneratedRegex(@"Domain assigned: ([A-Za-z0-9.\-]+\.[A-Za-z]{2,})")]
        private partial Regex domainAssigned();
    }
}
