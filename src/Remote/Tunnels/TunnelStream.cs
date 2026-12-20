using System.Buffers.Binary;
using System.Net.Sockets;
using System.Threading.Channels;
using DataChannelDotnet;

namespace AxoClient.Remote.Tunnels
{
    // Eine Verbindung von Minecraft, übertragen in einem Datenkanal. Jede Nachricht beginnt mit einem Byte: Daten, Quittung oder
    // Ende. Ohne Quittung schickt eine Seite höchstens ein Fenster voll, damit sich bei langsamer Leitung nichts aufstaut.
    internal sealed class TunnelStream
    {
        private const byte Data = 0;
        private const byte Ack = 1;
        private const byte End = 2;
        private const int ChunkSize = 16 * 1024;
        private const int Window = 256 * 1024;
        private const int AckEvery = Window / 8;
        private static readonly TimeSpan _openTimeout = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan _endTimeout = TimeSpan.FromSeconds(5);
        private readonly IRtcDataChannel _channel;
        private readonly TunnelPace _pace;
        private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
        private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly CancellationTokenSource _broken = new();
        private readonly SemaphoreSlim _acknowledged = new(0);
        private long _unacknowledged;
        private long _waiting;

        public TunnelStream(IRtcDataChannel channel, TunnelPace pace)
        {
            _channel = channel;
            _pace = pace;
            channel.OnBinaryReceivedSafe += (_, message) => receive(message.Data);
            channel.OnOpen += _ => _opened.TrySetResult();
            channel.OnClose += _ => Break();
            if (channel.IsOpen)
            {
                _opened.TrySetResult();
            }
        }

        // Die Leitung ist weg. Was schon da ist, kommt noch an.
        public void Break()
        {
            _incoming.Writer.TryComplete();
            // Nicht hier weiterlaufen: Das kann ein Thread der Bibliothek sein, und auf den wartet vielleicht gerade jemand.
            _ = _broken.CancelAsync();
        }

        // Der Server nimmt keine Verbindung an, er ist wohl gerade aus.
        public async Task Refuse()
        {
            trySend([End]);
            await finish();
        }

        public async Task Run(Socket socket)
        {
            using (socket)
            {
                socket.NoDelay = true;
                try
                {
                    await _opened.Task.WaitAsync(_openTimeout, _broken.Token);
                    var up = send(socket);
                    var down = write(socket);
                    if (await Task.WhenAny(up, down) == up)
                    {
                        await down.WaitAsync(_endTimeout);
                    }
                    else
                    {
                        socket.Shutdown(SocketShutdown.Both);
                        await up.WaitAsync(_endTimeout);
                    }
                }
                catch (Exception exception) when (exception is SocketException or OperationCanceledException or TimeoutException or ObjectDisposedException)
                {
                    trySend([End]);
                }
            }

            await finish();
        }

        // Das Ende soll drüben noch ankommen, bevor der Kanal verschwindet.
        private async Task finish()
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
            Break();
            (_channel as IDisposable)?.Dispose();
        }

        private async Task send(Socket socket)
        {
            var buffer = new byte[ChunkSize + 1];
            buffer[0] = Data;
            while (true)
            {
                int length;
                try
                {
                    length = await socket.ReceiveAsync(buffer.AsMemory(1), SocketFlags.None, _broken.Token);
                }
                catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
                {
                    length = 0;
                }

                if (length == 0)
                {
                    trySend([End]);
                    return;
                }

                while (Interlocked.Read(ref _unacknowledged) + length > Window)
                {
                    await _acknowledged.WaitAsync(_broken.Token);
                }

                var wait = _pace.Next(length);
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, _broken.Token);
                }

                Interlocked.Add(ref _unacknowledged, length);
                if (!trySend(buffer.AsSpan(0, length + 1)))
                {
                    return;
                }
            }
        }

        private async Task write(Socket socket)
        {
            var written = 0;
            await foreach (var data in _incoming.Reader.ReadAllAsync())
            {
                for (var rest = data.AsMemory(); rest.Length > 0;)
                {
                    rest = rest[await socket.SendAsync(rest, SocketFlags.None)..];
                }

                Interlocked.Add(ref _waiting, -data.Length);
                written += data.Length;
                if (written >= AckEvery)
                {
                    acknowledge(written);
                    written = 0;
                }
            }
        }

        private void acknowledge(int written)
        {
            Span<byte> message = stackalloc byte[5];
            message[0] = Ack;
            BinaryPrimitives.WriteInt32BigEndian(message[1..], written);
            trySend(message);
        }

        // Läuft in einem Thread der Bibliothek und darf nicht warten.
        private void receive(ReadOnlySpan<byte> message)
        {
            switch (message.Length > 0 ? message[0] : End)
            {
                case Data when Interlocked.Add(ref _waiting, message.Length - 1) <= Window:
                    _incoming.Writer.TryWrite(message[1..].ToArray());
                    break;
                case Ack when message.Length == 5:
                    Interlocked.Add(ref _unacknowledged, -BinaryPrimitives.ReadInt32BigEndian(message[1..]));
                    _acknowledged.Release();
                    break;
                case End:
                    _incoming.Writer.TryComplete();
                    break;
                default:
                    // Mehr als ein Fenster voll oder Unbekanntes: so verhält sich kein AxoClient.
                    Break();
                    break;
            }
        }

        private bool trySend(ReadOnlySpan<byte> message)
        {
            try
            {
                if (!_channel.IsOpen)
                {
                    return false;
                }

                _channel.Send(message);
                return true;
            }
            catch (Exception)
            {
                // Die Bibliothek meldet jeden Fehler nur als Exception. Er heißt immer: Der Kanal ist zu.
                Break();
                return false;
            }
        }
    }
}
