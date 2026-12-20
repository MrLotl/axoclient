using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace AxoClient.Remote
{
    // Verbindung zum AxoClient-Dienst, der die verschlüsselten Nachrichten zwischen AxoClient und Server-Programm weiterreicht.
    public sealed class RelaySocket : IDisposable
    {
        public const int NoHost = 4404;
        private const int MaxFrame = 1024 * 1024;
        private static readonly TimeSpan _pingInterval = TimeSpan.FromSeconds(25);
        private readonly ClientWebSocket _socket = new();
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly CancellationTokenSource _closed = new();
        private DateTimeOffset _lastReceived = DateTimeOffset.UtcNow;

        private RelaySocket()
        {
        }

        public int? CloseCode => (int?)_socket.CloseStatus;

        // Zum Testen auf dem eigenen PC: AXOCLIENT_REMOTE=ws://127.0.0.1:8787/v2
        public static string? OverrideUrl => Environment.GetEnvironmentVariable("AXOCLIENT_REMOTE") is { Length: > 0 } url ? url.TrimEnd('/') : null;

        public static async Task<RelaySocket> Connect(string baseUrl, string path, bool host, string? token, CancellationToken cancellationToken)
        {
            var relay = new RelaySocket();
            try
            {
                if (token != null)
                {
                    relay._socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
                }

                relay._socket.Options.KeepAliveInterval = TimeSpan.Zero;
                var url = baseUrl.Replace("https://", "wss://", StringComparison.OrdinalIgnoreCase).Replace("http://", "ws://", StringComparison.OrdinalIgnoreCase);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                var invoker = new HttpMessageInvoker(new SocketsHttpHandler { ConnectCallback = connect });
                await relay._socket.ConnectAsync(new Uri($"{url}/{path}?role={(host ? "host" : "client")}"), invoker, timeout.Token);
                _ = relay.ping();
                return relay;
            }
            catch
            {
                relay.Dispose();
                throw;
            }
        }

        // Am liebsten IPv4: daraus entsteht die Adresse, unter der man den Minecraft-Server erreicht.
        private static async ValueTask<Stream> connect(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            SocketException? error = null;
            foreach (var address in addresses.OrderBy(address => address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1))
            {
                var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(address, context.DnsEndPoint.Port, cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (SocketException exception)
                {
                    error = exception;
                    socket.Dispose();
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }

            throw error ?? new SocketException((int)SocketError.HostNotFound);
        }

        // Der Dienst begrüßt beide Seiten mit { "type": "hello", "ip": "..." }.
        internal static string? IpOf(string control)
        {
            using var document = JsonDocument.Parse(control);
            return document.RootElement.TryGetProperty("ip", out var ip) && IPAddress.TryParse(ip.GetString(), out var address) && !IPAddress.IsLoopback(address)
                ? address.ToString()
                : null;
        }

        // Beim Tunnel nennt er dem Freund auch die Adressen für STUN und TURN.
        internal static IReadOnlyList<string> IceOf(string control)
        {
            using var document = JsonDocument.Parse(control);
            return document.RootElement.TryGetProperty("ice", out var ice) && ice.ValueKind == JsonValueKind.Array
                ? ice.EnumerateArray().Select(server => server.GetString()!).ToList()
                : [];
        }

        public Task Send(byte[] data) => send(data, WebSocketMessageType.Binary);

        public Task Send(string text) => send(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text);

        private async Task send(byte[] data, WebSocketMessageType type)
        {
            await _sendLock.WaitAsync(_closed.Token);
            try
            {
                await _socket.SendAsync(data, type, endOfMessage: true, _closed.Token);
            }
            finally
            {
                _sendLock.Release();
            }
        }

        // Liest, bis die Verbindung endet. Text kommt nur vom Dienst selbst, alles zwischen den beiden Seiten ist binär.
        public async Task Receive(Func<byte[], Task> onData, Func<string, Task>? onControl, CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closed.Token);
            var buffer = new byte[64 * 1024];
            using var message = new MemoryStream();
            while (true)
            {
                var result = await _socket.ReceiveAsync(buffer, linked.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                _lastReceived = DateTimeOffset.UtcNow;
                await message.WriteAsync(buffer.AsMemory(0, result.Count), linked.Token);
                if (message.Length > MaxFrame)
                {
                    throw new WebSocketException("Nachricht zu groß");
                }

                if (!result.EndOfMessage)
                {
                    continue;
                }

                var data = message.ToArray();
                message.SetLength(0);
                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    await onData(data);
                }
                else if (Encoding.UTF8.GetString(data) is var text && text != "pong" && onControl != null)
                {
                    await onControl(text);
                }
            }
        }

        // Ohne Antwort ist die Leitung tot, auch wenn das Betriebssystem es noch nicht gemerkt hat.
        private async Task ping()
        {
            try
            {
                while (true)
                {
                    await Task.Delay(_pingInterval, _closed.Token);
                    if (DateTimeOffset.UtcNow - _lastReceived > _pingInterval * 2.5)
                    {
                        _socket.Abort();
                        return;
                    }

                    await Send("ping");
                }
            }
            catch (Exception exception) when (IsConnectionError(exception))
            {
            }
        }

        public async Task Close()
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _sendLock.WaitAsync(timeout.Token);
                try
                {
                    await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", timeout.Token);
                }
                finally
                {
                    _sendLock.Release();
                }
            }
            catch (Exception exception) when (IsConnectionError(exception))
            {
            }
        }

        public static bool IsConnectionError(Exception exception) =>
            exception is WebSocketException or IOException or HttpRequestException or OperationCanceledException or ObjectDisposedException
                or InvalidOperationException or SocketException;

        public void Dispose()
        {
            _closed.Cancel();
            _socket.Dispose();
        }
    }
}
