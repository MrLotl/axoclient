using System.Security.Cryptography;
using System.Text;
using AxoClient.Common;
using AxoClient.DataModel.Settings;
using AxoClient.Instances.Contract;
using AxoClient.Integrations.Contract;
using AxoClient.Settings.Contract;
using DiscordRPC;
using DiscordRPC.Message;

namespace AxoClient.Integrations
{
    public sealed class DiscordIntegration : IDisposable, IDiscordIntegration
    {
        private readonly ISettingsManager _settings;
        private readonly IGameActivity _activity;
        private readonly IAppLog _appLog;
        private readonly IServerPing _serverPing;
        private const string AppId = "1550925254124118067";
        private const string ImageKey = "axolotl";
        private const int MaxText = 128;

        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly DateTimeOffset _launcherStartedAt = DateTimeOffset.Now;
        private DiscordRpcClient? _client;
        private bool _started;

        public DiscordIntegration(ISettingsManager settings, IGameActivity activity, IAppLog appLog, IServerPing serverPing)
        {
            _settings = settings;
            _activity = activity;
            _appLog = appLog;
            _serverPing = serverPing;
            activity.Changed += update;
            settings.Changed += _ => update();
        }

        public event Action<string, string?>? JoinRequested;

        public async Task Start()
        {
            await _gate.WaitAsync();
            try
            {
                _started = true;
            }
            finally
            {
                _gate.Release();
            }

            _ = Task.Run(updatePresence);
        }

        private void update() => _ = updatePresence();

        private async Task updatePresence()
        {
            await _gate.WaitAsync();
            try
            {
                if (!_started)
                {
                    return;
                }

                var integrations = _settings.Current.Integrations;
                var playing = _activity.InstanceName != null;
                if (!integrations.DiscordRpc || (!playing && integrations.DiscordShow != DiscordShow.Always))
                {
                    _client?.ClearPresence();
                    if (!integrations.DiscordRpc)
                    {
                        await disconnect();
                    }

                    return;
                }
                if (!await connect())
                {
                    return;
                }

                if (!playing)
                {
                    await setLauncherPresence();
                    return;
                }
                try
                {
                    var streamer = _settings.Current.Integrations.StreamerMode;
                    var server = streamer ? null : _activity.JoinAddress;
                    var invited = InviteAddress.Is(server);
                    if (invited)
                    {
                        server = null;
                    }

                    var presence = new RichPresence
                    {
                        Details = await limit(_activity.InstanceName ?? AppInfo.Name),
                        State = await limit(invited ? "Auf dem Server eines Freundes" : server != null ? $"Auf {server}" : $"Minecraft {_activity.Minecraft}"),
                        Timestamps = new Timestamps((_activity.StartedAt ?? DateTimeOffset.Now).UtcDateTime),
                        Assets = new Assets { LargeImageKey = ImageKey, LargeImageText = AppInfo.Name }
                    };
                    if (server != null && _settings.Current.Social.AllowJoin)
                    {
                        presence.Party = new Party
                        {
                            ID = "axo-" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(server)))[..16].ToLowerInvariant(),
                            Size = 1,
                            Max = 100,
                            Privacy = Party.PrivacySetting.Public
                        };
                        var secret = server + "\n" + _activity.Minecraft;
                        presence.Secrets = new Secrets { JoinSecret = secret.Length <= MaxText ? secret : server[..Math.Min(server.Length, MaxText)] };
                    }
                    _client!.SetPresence(presence);
                }
                catch (Exception exception)
                {
                    _appLog.Warn("Discord-Status setzen", exception);
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        private Task setLauncherPresence()
        {
            try
            {
                _client!.SetPresence(new RichPresence
                {
                    Details = "Im Launcher",
                    Timestamps = new Timestamps(_launcherStartedAt.UtcDateTime),
                    Assets = new Assets { LargeImageKey = ImageKey, LargeImageText = AppInfo.Name }
                });
            }
            catch (Exception exception)
            {
                _appLog.Warn("Discord-Status setzen", exception);
            }

            return Task.CompletedTask;
        }

        private Task<bool> connect()
        {
            if (_client != null)
            {
                return Task.FromResult(true);
            }

            try
            {
                var client = new DiscordRpcClient(AppId);
                client.RegisterUriScheme();
                client.OnJoin += onJoin;
                client.OnJoinRequested += (_, request) => client.Respond(request, true);
                client.Initialize();
                client.Subscribe(EventType.Join | EventType.JoinRequest);
                _client = client;
                return Task.FromResult(true);
            }
            catch (Exception exception)
            {
                _appLog.Warn("Discord-Verbindung aufbauen", exception);
                return Task.FromResult(false);
            }
        }

        private void onJoin(object sender, JoinMessage arguments)
        {
            _ = handle();

            // async ohne await ist Absicht: Der Auslöser wartet nicht, Fehler sollen ihn nicht treffen.
            async Task handle()
            {
                var parts = arguments.Secret.Split('\n', 2);
                if (parts[0].Length > 0 && _serverPing.IsValidAddress(parts[0]))
                {
                    JoinRequested?.Invoke(parts[0], parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null);
                }
            }
        }

        private Task<string> limit(string text) => Task.FromResult(text.Length switch
        {
            < 2 => text.PadRight(2),
            > MaxText => text[..(MaxText - 3)] + "...",
            _ => text
        });

        private Task disconnect()
        {
            _client?.Dispose();
            _client = null;
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _gate.Wait();
            try
            {
                _client?.Dispose();
                _client = null;
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
