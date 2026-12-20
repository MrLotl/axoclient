using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.Instances.Contract;
using AxoClient.Remote.Hosts;

namespace AxoClient.Remote.Tunnels
{
    public sealed class TunnelProxy : ITunnelProxy, IDisposable
    {
        private readonly IRelayAccess _access;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;
        private readonly ITunnelNames _names;
        private readonly ConcurrentDictionary<string, Route> _routes = new();

        public TunnelProxy(IRelayAccess access, IJsonHelper jsonHelper, IAppLog appLog, ITunnelNames names)
        {
            _names = names;
            _access = access;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
        }

        public async Task<string> Open(string address, CancellationToken cancellationToken = default)
        {
            var name = InviteAddress.NameOf(address);
            var link = name == null ? address : await _names.Resolve(name, cancellationToken);
            if (TunnelAddress.Parse(link) is not { } target)
            {
                return address;
            }

            if (!TunnelLibrary.Available)
            {
                throw new AxoException("tunnel.unsupported");
            }

            var key = target.ToString();
            Route route;
            lock (_routes)
            {
                if (!_routes.TryGetValue(key, out route!))
                {
                    _routes[key] = route = new Route(target, connect, _appLog);
                }

                if (name != null)
                {
                    route.Address = address.Trim();
                }
            }

            await route.Peer(cancellationToken);
            return route.Local;
        }

        public string Original(string address) => _routes.Values.FirstOrDefault(route => route.Local == address)?.Address ?? address;

        private async Task<TunnelPeer> connect(TunnelAddress target, CancellationToken cancellationToken)
        {
            try
            {
                using var link = await RemoteLink.Connect(_access.BaseUrl, target.Room, await _access.Token(cancellationToken), TunnelAddress.KeyId, target.Secret,
                    cancellationToken, "tunnel");
                var peer = await TunnelPeer.Connect(link.Ice, async offer =>
                    (await link.Call("tunnel.open", new TunnelOffer(offer, [.. link.Ice]), cancellationToken).WaitAsync(TimeSpan.FromSeconds(15), cancellationToken))
                        .Deserialize<TunnelAnswer>(_jsonHelper.Options)!.Sdp, cancellationToken);
                await link.Close();
                _ = _appLog.Info(peer.Relayed ? "Über einen Zwischenserver mit dem Server eines Freundes verbunden" : "Direkt mit dem Server eines Freundes verbunden");
                return peer;
            }
            catch (TimeoutException)
            {
                throw new AxoException("tunnel.offline");
            }
            catch (AxoException exception) when (exception.Code.StartsWith("remote.", StringComparison.Ordinal) && exception.Code != "remote.serviceOffline")
            {
                throw new AxoException(exception.Code switch
                {
                    "remote.loginNeeded" => "tunnel.loginNeeded",
                    "remote.busy" => "tunnel.busy",
                    _ => "tunnel.offline"
                });
            }
        }

        // Ein Port auf diesem PC, der zu einem bestimmten Server führt. Er bleibt, bis AxoClient endet. So kann Minecraft auch nach
        // einer Unterbrechung neu verbinden.
        private sealed class Route : IDisposable
        {
            private static readonly TimeSpan _idle = TimeSpan.FromMinutes(3);
            private readonly Func<TunnelAddress, CancellationToken, Task<TunnelPeer>> _connect;
            private readonly IAppLog _appLog;
            private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
            private readonly SemaphoreSlim _lock = new(1, 1);
            private readonly CancellationTokenSource _stop = new();
            private TunnelPeer? _peer;

            public Route(TunnelAddress target, Func<TunnelAddress, CancellationToken, Task<TunnelPeer>> connect, IAppLog appLog)
            {
                Target = target;
                Address = target.ToString();
                _connect = connect;
                _appLog = appLog;
                _listener.Start();
                Local = _listener.LocalEndpoint.ToString()!;
                _ = accept();
            }

            public TunnelAddress Target { get; }

            // Womit auch andere beitreten können: der Name des Servers, wenn es einen gibt.
            public string Address { get; set; }

            public string Local { get; }

            public async Task<TunnelPeer> Peer(CancellationToken cancellationToken)
            {
                await _lock.WaitAsync(cancellationToken);
                try
                {
                    if (_peer is { Closed.IsCompleted: false } open)
                    {
                        return open;
                    }

                    _peer?.Dispose();
                    _peer = null;
                    _peer = await _connect(Target, cancellationToken);
                    _ = closeWhenIdle(_peer);
                    return _peer;
                }
                finally
                {
                    _lock.Release();
                }
            }

            private async Task accept()
            {
                try
                {
                    while (true)
                    {
                        _ = carry(await _listener.AcceptSocketAsync(_stop.Token));
                    }
                }
                catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException)
                {
                }
            }

            private async Task carry(Socket socket)
            {
                try
                {
                    await (await Peer(_stop.Token)).Carry(socket);
                }
                catch (Exception exception)
                {
                    socket.Dispose();
                    _appLog.Warn("Verbindung zum Server eines Freundes fehlgeschlagen: " + exception.Message);
                }
            }

            private static async Task closeWhenIdle(TunnelPeer peer)
            {
                var last = DateTimeOffset.UtcNow;
                while (!peer.Closed.IsCompleted && DateTimeOffset.UtcNow - last < _idle)
                {
                    await Task.WhenAny(peer.Closed, Task.Delay(TimeSpan.FromSeconds(20)));
                    if (peer.Streams > 0)
                    {
                        last = DateTimeOffset.UtcNow;
                    }
                }

                peer.Dispose();
            }

            public void Dispose()
            {
                _stop.Cancel();
                _listener.Dispose();
                _peer?.Dispose();
            }
        }

        public void Dispose()
        {
            foreach (var route in _routes.Values)
            {
                route.Dispose();
            }
        }
    }
}
