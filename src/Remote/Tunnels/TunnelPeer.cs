using System.Collections.Concurrent;
using System.Net.Sockets;
using AxoClient.Common;
using DataChannelDotnet;
using DataChannelDotnet.Bindings;
using DataChannelDotnet.Data;
using DataChannelDotnet.Impl;

namespace AxoClient.Remote.Tunnels
{
    // Die Verbindung zwischen zwei Rechnern, direkt oder über TURN. Verschlüsselt ist sie mit DTLS. Die Fingerabdrücke dafür stehen
    // in Angebot und Antwort, und die gehen nur durch die schon gesicherte Verbindung (SecureHandshake).
    internal sealed class TunnelPeer : IDisposable
    {
        private const string ControlLabel = "control";
        private const string StreamLabel = "minecraft";
        private const int MaxStreams = 8;
        private static readonly TimeSpan _gatherTimeout = TimeSpan.FromSeconds(4);
        private static readonly TimeSpan _connectTimeout = TimeSpan.FromSeconds(25);
        private static readonly ConcurrentDictionary<TunnelPeer, bool> _open = new();
        private readonly RtcPeerConnection _connection;
        private readonly TaskCompletionSource _gathered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ConcurrentDictionary<TunnelStream, bool> _streams = new();
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TunnelPace _pace = new();
        private readonly Lock _channels = new();
        private readonly Func<CancellationToken, Task<Socket>>? _target;
        private IRtcDataChannel? _control;
        private int _disposed;

        private TunnelPeer(IReadOnlyList<string> ice, Func<CancellationToken, Task<Socket>>? target)
        {
            _target = target;
            _connection = new RtcPeerConnection(new RtcPeerConfiguration { IceServers = [.. ice] });
            _connection.OnGatheringStateChange += (_, state) =>
            {
                if (state == rtcGatheringState.RTC_GATHERING_COMPLETE)
                {
                    _gathered.TrySetResult();
                }
            };
            _connection.OnConnectionStateChange += (_, state) =>
            {
                if (state == rtcState.RTC_CONNECTED)
                {
                    _connected.TrySetResult();
                }
                else if (state is rtcState.RTC_DISCONNECTED or rtcState.RTC_FAILED or rtcState.RTC_CLOSED)
                {
                    _closed.TrySetResult();
                }
            };
            _connection.OnDataChannel += (_, channel) =>
            {
                // Beim Schließen wartet die Bibliothek auf diesen Aufruf und sperrt dabei den Kanal. Dann darf ihn hier niemand anfassen.
                lock (_channels)
                {
                    if (_disposed == 0)
                    {
                        onChannel(channel);
                    }
                }
            };
            _open[this] = true;
            _ = closeStreams();
        }

        // Vor dem Beenden: meldet sich die Bibliothek danach noch einmal, stürzt das Programm ab.
        public static async Task CloseAll()
        {
            var peers = _open.Keys.ToList();
            peers.ForEach(peer => peer.Dispose());
            await Task.WhenAll(peers.Select(peer => peer._released.Task));
        }

        public Task Closed => _closed.Task;

        public Task Connected => _connected.Task;

        public int Streams => _streams.Count;

        // Geht das Spiel über einen Zwischenserver? Dann ist der Ping höher.
        public bool Relayed => _connection.TryGetSelectedCandidatePair(out var pair) && (isRelay(pair?.LocalCandidate) || isRelay(pair?.RemoteCandidate));

        private static bool isRelay(string? candidate) => candidate?.Contains("typ relay", StringComparison.Ordinal) ?? false;

        // Die Seite des Freundes: macht ein Angebot, holt die Antwort und wartet, bis die Verbindung steht.
        public static async Task<TunnelPeer> Connect(IReadOnlyList<string> ice, Func<string, Task<string>> exchange, CancellationToken cancellationToken)
        {
            var peer = new TunnelPeer(ice, null);
            try
            {
                peer._control = peer._connection.CreateDataChannel(new RtcCreateDataChannelArgs { Label = ControlLabel, Protocol = RtcDataChannelProtocol.Binary });
                var answer = await exchange(await peer.description(cancellationToken));
                peer._connection.SetRemoteDescription(new RtcDescription { Sdp = answer, Type = RtcDescriptionType.Answer });
                await peer.established(cancellationToken);
                return peer;
            }
            catch
            {
                peer.Dispose();
                throw;
            }
        }

        // Die Seite des Servers. Für jede Verbindung von Minecraft liefert "target" eine zum Server auf diesem Rechner.
        public static async Task<(TunnelPeer Peer, string Answer)> Accept(IReadOnlyList<string> ice, string offer, Func<CancellationToken, Task<Socket>> target,
            CancellationToken cancellationToken)
        {
            var peer = new TunnelPeer(ice, target);
            try
            {
                peer._connection.SetRemoteDescription(new RtcDescription { Sdp = offer, Type = RtcDescriptionType.Offer });
                var answer = await peer.description(cancellationToken);
                _ = peer.giveUp();
                return (peer, answer);
            }
            catch
            {
                peer.Dispose();
                throw;
            }
        }

        // Wartet, bis alle eigenen Adressen bekannt sind. Antwortet STUN oder TURN nicht, muss es mit den übrigen gehen.
        private async Task<string> description(CancellationToken cancellationToken)
        {
            try
            {
                await _gathered.Task.WaitAsync(_gatherTimeout, cancellationToken);
            }
            catch (TimeoutException)
            {
            }

            return _connection.LocalDescription is { Length: > 0 } sdp ? sdp : throw new AxoException("tunnel.noRoute");
        }

        private async Task established(CancellationToken cancellationToken)
        {
            try
            {
                if (await Task.WhenAny(_connected.Task, _closed.Task).WaitAsync(_connectTimeout, cancellationToken) == _connected.Task)
                {
                    return;
                }
            }
            catch (TimeoutException)
            {
            }

            throw new AxoException("tunnel.noRoute");
        }

        private async Task giveUp()
        {
            try
            {
                await established(CancellationToken.None);
            }
            catch (AxoException)
            {
                _closed.TrySetResult();
            }
        }

        // Minecraft hat sich auf diesem PC gemeldet: ab damit zum Server des Freundes.
        public Task Carry(Socket socket)
        {
            var channel = _connection.CreateDataChannel(new RtcCreateDataChannelArgs { Label = StreamLabel, Protocol = RtcDataChannelProtocol.Binary });
            return run(new TunnelStream(channel, _pace), () => Task.FromResult(socket));
        }

        private void onChannel(IRtcDataChannel channel)
        {
            if (_target == null || channel.Label != StreamLabel || _streams.Count >= MaxStreams)
            {
                _control ??= channel;
                return;
            }

            // Sofort zuhören, die ersten Daten können schon unterwegs sein.
            _ = run(new TunnelStream(channel, _pace), async () =>
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                return await _target(timeout.Token);
            });
        }

        private async Task run(TunnelStream stream, Func<Task<Socket>> open)
        {
            _streams[stream] = true;
            if (_closed.Task.IsCompleted)
            {
                stream.Break();
            }

            try
            {
                Socket socket;
                try
                {
                    socket = await open();
                }
                catch (Exception exception) when (exception is SocketException or OperationCanceledException)
                {
                    await stream.Refuse();
                    return;
                }

                await stream.Run(socket);
            }
            finally
            {
                _streams.TryRemove(stream, out _);
            }
        }

        private async Task closeStreams()
        {
            await _closed.Task;
            foreach (var stream in _streams.Keys)
            {
                stream.Break();
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _closed.TrySetResult();
                // Nicht im Thread der Bibliothek, der vielleicht gerade hierher gemeldet hat.
                _ = Task.Run(() =>
                {
                    lock (_channels)
                    {
                    }

                    _connection.Dispose();
                    _open.TryRemove(this, out _);
                    _released.TrySetResult();
                });
            }
        }
    }
}
