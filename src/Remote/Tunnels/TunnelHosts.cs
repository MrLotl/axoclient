using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.Remote.Security;
using AxoClient.Servers.Contract;

namespace AxoClient.Remote.Tunnels
{
    // Wo der AxoClient-Dienst steht. Das Server-Programm bekommt die Adresse anders als AxoClient.
    public sealed record TunnelRelay(string BaseUrl);

    public sealed record TunnelView(bool Supported, string? Address, bool Online, int Friends, string? PublicAddress);

    public sealed record TunnelOffer(string Sdp, List<string> Ice);

    public sealed record TunnelAnswer(string Sdp);

    public sealed class TunnelsDocument : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public Dictionary<string, TunnelEntry> Servers { get; set; } = [];

        // Zweite Adresse für alle, die den Namen des Servers kennen. So bleiben Einladungen gültig, wenn sie wieder wegfällt.
        public Dictionary<string, TunnelEntry> Public { get; set; } = [];
    }

    public sealed record TunnelEntry(byte[] RoomKey, byte[] Secret);

    // Lässt Freunde über AxoClient auf die Server dieses Rechners, ohne dass ein Port offen sein muss.
    public sealed partial class TunnelHosts : IDisposable
    {
        private const int MaxFriends = 100;
        private const string PublicSuffix = "|public";
        private readonly ILocalServerManager _servers;
        private readonly IEventHub _events;
        private readonly IJsonHelper _jsonHelper;
        private readonly IExceptionHelper _exceptionHelper;
        private readonly IAppLog _appLog;
        private readonly string _baseUrl;
        private readonly string _file;
        private readonly JsonStore<TunnelsDocument> _store;
        private readonly SemaphoreSlim _lock = new(1, 1);
        private readonly ConcurrentDictionary<string, Share> _shares = new();
        private volatile bool _disposed;

        public TunnelHosts(AppPaths paths, TunnelRelay relay, ILocalServerManager servers, IEventHub events, IJsonStoreFactory stores, IJsonHelper jsonHelper,
            IExceptionHelper exceptionHelper, IAppLog appLog)
        {
            _file = paths.TunnelsJson;
            _baseUrl = relay.BaseUrl;
            _servers = servers;
            _events = events;
            _jsonHelper = jsonHelper;
            _exceptionHelper = exceptionHelper;
            _appLog = appLog;
            _store = stores.Create<TunnelsDocument>(paths.Fs, _file);
        }

        private sealed class Share(int port, RoomKey room) : IDisposable
        {
            public int Port { get; } = port;
            public RoomKey Room { get; } = room;
            public CancellationTokenSource Stop { get; } = new();
            public ConcurrentDictionary<TunnelPeer, bool> Peers { get; } = new();
            public bool Online { get; set; }

            public void Dispose()
            {
                Stop.Cancel();
                foreach (var peer in Peers.Keys)
                {
                    peer.Dispose();
                }
            }
        }

        public Task Start()
        {
            _events.Published += onEvent;
            _ = reconcile();
            return Task.CompletedTask;
        }

        public async Task<TunnelView> View(string serverId)
        {
            var document = await _store.Load();
            var share = _shares.GetValueOrDefault(serverId);
            var friends = (share?.Peers.Count ?? 0) + (_shares.GetValueOrDefault(serverId + PublicSuffix)?.Peers.Count ?? 0);
            return new TunnelView(TunnelLibrary.Available, addressOf(document.Servers.GetValueOrDefault(serverId)), share?.Online ?? false, friends,
                addressOf(document.Public.GetValueOrDefault(serverId)));
        }

        // Ausschalten macht alte Einladungen ungültig: beim nächsten Mal gibt es eine neue Adresse.
        public Task<TunnelView> Set(string serverId, bool enabled, CancellationToken cancellationToken) =>
            change(serverId, enabled, document =>
            {
                if (enabled)
                {
                    document.Servers.TryAdd(serverId, newEntry());
                }
                else
                {
                    document.Servers.Remove(serverId);
                    document.Public.Remove(serverId);
                }
            }, cancellationToken);

        // Für alle oder nur mit Einladung. Wer über die öffentliche Adresse spielt, fliegt beim Ausschalten hinaus.
        public Task<TunnelView> SetPublic(string serverId, bool enabled, CancellationToken cancellationToken) =>
            change(serverId, enabled, document =>
            {
                if (enabled)
                {
                    document.Servers.TryAdd(serverId, newEntry());
                    document.Public.TryAdd(serverId, newEntry());
                }
                else
                {
                    document.Public.Remove(serverId);
                }
            }, cancellationToken);

        private static TunnelEntry newEntry() => new(RoomKey.Create().Key, TunnelAddress.NewSecret());

        private async Task<TunnelView> change(string serverId, bool enabled, Action<TunnelsDocument> apply, CancellationToken cancellationToken)
        {
            await _servers.Get(serverId, cancellationToken);
            if (enabled && !TunnelLibrary.Available)
            {
                throw new AxoException("tunnel.unsupported");
            }

            await _store.Update(document =>
            {
                apply(document);
                return Task.CompletedTask;
            });
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(_file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            await reconcile();
            _events.Publish("servers.changed");
            return await View(serverId);
        }

        private static string? addressOf(TunnelEntry? entry) =>
            entry == null ? null : new TunnelAddress(TunnelAddress.RoomOf(new RoomKey(entry.RoomKey)), entry.Secret).ToString();

        private void onEvent(string type, object? data)
        {
            if (type == "servers.changed")
            {
                _ = reconcile();
            }
        }

        // Erreichbar ist ein Server nur, solange er läuft und freigegeben ist.
        private async Task reconcile()
        {
            await _lock.WaitAsync();
            try
            {
                var document = await _store.Load();
                var entries = document.Servers.Concat(document.Public.Select(entry => KeyValuePair.Create(entry.Key + PublicSuffix, entry.Value))).ToDictionary();
                if (_disposed || (entries.Count == 0 && _shares.IsEmpty))
                {
                    return;
                }

                var ports = (await _servers.List()).Where(server => server.Running && !server.Stopping).ToDictionary(server => server.Id, server => server.Port);
                int portOf(string key) => ports.GetValueOrDefault(key.Replace(PublicSuffix, "", StringComparison.Ordinal));
                foreach (var (id, share) in _shares)
                {
                    if (!entries.TryGetValue(id, out var entry) || portOf(id) != share.Port || !entry.RoomKey.AsSpan().SequenceEqual(share.Room.Key))
                    {
                        _shares.TryRemove(id, out _);
                        share.Dispose();
                    }
                }

                foreach (var (id, entry) in entries)
                {
                    if (!_shares.ContainsKey(id) && portOf(id) is var port and > 0 && TunnelLibrary.Available)
                    {
                        open(id, entry, port);
                    }
                }
            }
            catch (Exception exception)
            {
                _appLog.Warn("Beitreten über AxoClient konnte nicht vorbereitet werden", exception);
            }
            finally
            {
                _lock.Release();
            }
        }

        private void open(string id, TunnelEntry entry, int port)
        {
            var share = new Share(port, new RoomKey(entry.RoomKey));
            var router = new MessageRouter(_ => Task.CompletedTask, _jsonHelper, _appLog, _exceptionHelper);
            router.On<TunnelOffer>("tunnel.open", async (offer, cancellationToken) => await accept(share, offer, cancellationToken));
            var listener = new HostListener(_baseUrl, share.Room, keyId => keyId == TunnelAddress.KeyId ? entry.Secret : null, _appLog,
                "tunnel/" + TunnelAddress.RoomOf(share.Room))
            {
                Connected = () => setOnline(share, true),
                Disconnected = () => setOnline(share, false),
                Received = (peer, text) => router.Handle(text, peer.Send)
            };
            _shares[id] = share;
            _ = listener.Run(share.Stop.Token);
        }

        private void setOnline(Share share, bool online)
        {
            share.Online = online;
            _events.Publish("tunnels.changed");
        }

        private async Task<TunnelAnswer> accept(Share share, TunnelOffer offer, CancellationToken cancellationToken)
        {
            if (share.Peers.Count >= MaxFriends)
            {
                throw new AxoException("tunnel.busy");
            }

            // Das Angebot kommt von außen. Dieser Rechner soll damit nicht irgendwen anfunken.
            var ice = (offer.Ice ?? []).Where(server => iceServer().IsMatch(server)).Take(4).ToList();
            var (peer, answer) = await TunnelPeer.Accept(ice, offer.Sdp ?? "", token => connect(share.Port, token), cancellationToken);
            share.Peers[peer] = true;
            if (share.Stop.IsCancellationRequested)
            {
                peer.Dispose();
            }

            _ = watch();
            return new TunnelAnswer(answer);

            async Task watch()
            {
                _events.Publish("tunnels.changed");
                if (await Task.WhenAny(peer.Connected, peer.Closed) == peer.Connected)
                {
                    _ = _appLog.Info("Jemand ist über AxoClient mit einem Server verbunden, " + (peer.Relayed ? "über einen Zwischenserver" : "direkt"));
                }
                else if (!share.Stop.IsCancellationRequested)
                {
                    _appLog.Warn("Jemand wollte über AxoClient auf einen Server, aber zwischen den Anschlüssen kam keine Verbindung zustande");
                }

                await peer.Closed;
                share.Peers.TryRemove(peer, out _);
                peer.Dispose();
                _events.Publish("tunnels.changed");
            }
        }

        private static async Task<Socket> connect(int port, CancellationToken cancellationToken)
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
                return socket;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        [GeneratedRegex(@"^(stun:|turn:[^@\s]{1,600}@)(stun|turn)\.cloudflare\.com:\d{2,5}(\?transport=udp)?$")]
        private static partial Regex iceServer();

        public void Dispose()
        {
            _disposed = true;
            _events.Published -= onEvent;
            foreach (var share in _shares.Values)
            {
                share.Dispose();
            }
        }
    }
}
