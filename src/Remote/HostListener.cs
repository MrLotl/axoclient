using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.Remote.Security;

namespace AxoClient.Remote
{
    // Die Seite des Server-Programms: wartet in seinem Raum auf AxoClient und baut mit jedem eine eigene verschlüsselte Sitzung auf.
    public sealed class HostListener
    {
        private readonly string _baseUrl;
        private readonly RoomKey _room;
        private readonly string _path;
        private readonly Func<string, byte[]?> _secretOf;
        private readonly IAppLog _appLog;
        private readonly ConcurrentDictionary<uint, HostPeer> _peers = new();

        public HostListener(string baseUrl, RoomKey room, Func<string, byte[]?> secretOf, IAppLog appLog, string? path = null)
        {
            _baseUrl = baseUrl;
            _room = room;
            _path = path ?? "remote/" + room.Room;
            _secretOf = secretOf;
            _appLog = appLog;
        }

        // Nur Nachrichten, die sich entschlüsseln ließen. Der Absender kennt also das Geheimnis.
        public Func<HostPeer, string, Task>? Received { get; set; }

        public Action<HostPeer>? Ready { get; set; }

        public Action<HostPeer>? Gone { get; set; }

        public Action<string>? PublicAddress { get; set; }

        public Action? Connected { get; set; }

        public Action? Disconnected { get; set; }

        public async Task Run(CancellationToken cancellationToken)
        {
            var delay = TimeSpan.FromSeconds(1);
            while (!cancellationToken.IsCancellationRequested)
            {
                var started = DateTimeOffset.UtcNow;
                try
                {
                    await connect(cancellationToken);
                }
                catch (Exception exception) when (RelaySocket.IsConnectionError(exception))
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        _appLog.Warn("Verbindung zum AxoClient-Dienst getrennt: " + exception.Message);
                    }
                }

                delay = DateTimeOffset.UtcNow - started > TimeSpan.FromMinutes(1) ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(Math.Min(60, delay.TotalSeconds * 2));
                try
                {
                    await Task.Delay(delay, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        public async Task Disconnect(string keyId)
        {
            foreach (var peer in _peers.Values.Where(peer => peer.KeyId == keyId))
            {
                await peer.Close();
            }
        }

        private async Task connect(CancellationToken cancellationToken)
        {
            using var relay = await RelaySocket.Connect(_baseUrl, _path, host: true, _room.Token, cancellationToken);
            try
            {
                Connected?.Invoke();
                await relay.Receive(data => onData(relay, data), onControl, cancellationToken);
            }
            finally
            {
                Disconnected?.Invoke();
                foreach (var conn in _peers.Keys)
                {
                    remove(conn);
                }

                await relay.Close();
            }
        }

        private async Task onData(RelaySocket relay, byte[] frame)
        {
            if (frame.Length <= 4)
            {
                return;
            }

            var conn = BinaryPrimitives.ReadUInt32BigEndian(frame);
            if (!_peers.TryGetValue(conn, out var peer))
            {
                if (SecureHandshake.Accept(frame[4..], _secretOf) is not { } accepted)
                {
                    await relay.Send(JsonSerializer.Serialize(new { type = "close", conn }));
                    return;
                }

                _peers[conn] = new HostPeer(relay, conn, accepted.KeyId, accepted.Session);
                await relay.Send(HostPeer.Frame(conn, accepted.Answer));
                return;
            }

            string? text;
            try
            {
                text = peer.Open(frame.AsSpan(4));
            }
            catch (CryptographicException)
            {
                _appLog.Warn("Verbindung mit falschem Schlüssel abgewiesen");
                remove(conn);
                await peer.Close();
                return;
            }

            if (!peer.Ready)
            {
                peer.Ready = true;
                Ready?.Invoke(peer);
            }

            if (text != null && Received != null)
            {
                await Received(peer, text);
            }
        }

        private Task onControl(string text)
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            switch (root.GetProperty("type").GetString())
            {
                case "hello" when RelaySocket.IpOf(text) is { } address:
                    PublicAddress?.Invoke(address);
                    break;
                case "close":
                    remove(root.GetProperty("conn").GetUInt32());
                    break;
            }

            return Task.CompletedTask;
        }

        private void remove(uint conn)
        {
            if (_peers.TryRemove(conn, out var peer))
            {
                if (peer.Ready)
                {
                    Gone?.Invoke(peer);
                }

                peer.Dispose();
            }
        }
    }
}
