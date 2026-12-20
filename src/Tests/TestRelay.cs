using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;

namespace AxoClient.Tests
{
    // Verhält sich wie service/src/remote-room.js. Jeder Pfad ist ein eigener Raum.
    internal sealed class TestRelay : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly ConcurrentDictionary<uint, WebSocket> _clients = new();
        private readonly SemaphoreSlim _toHost = new(1, 1);
        private readonly ConcurrentDictionary<string, WebSocket> _hosts = new();
        private int _next;

        public TestRelay()
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            Url = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}";
            probe.Stop();
            _listener.Prefixes.Add(Url + "/");
            _listener.Start();
            _ = accept();
        }

        public string Url { get; }

        private async Task accept()
        {
            try
            {
                while (true)
                {
                    var context = await _listener.GetContextAsync();
                    var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
                    var room = context.Request.Url!.AbsolutePath;
                    _ = context.Request.QueryString["role"] == "host" ? serveHost(socket, room) : serveClient(socket, room, (uint)Interlocked.Increment(ref _next));
                }
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
            {
            }
        }

        private async Task serveHost(WebSocket socket, string room)
        {
            _hosts[room] = socket;
            await read(socket, async (data, text) =>
            {
                if (text)
                {
                    using var document = JsonDocument.Parse(data);
                    var conn = document.RootElement.GetProperty("conn").GetUInt32();
                    if (_clients.TryGetValue(conn, out var closing))
                    {
                        await closing.CloseOutputAsync((WebSocketCloseStatus)4403, "closed by host", CancellationToken.None);
                    }
                }
                else if (_clients.TryGetValue(BinaryPrimitives.ReadUInt32BigEndian(data), out var client))
                {
                    await client.SendAsync(data.AsMemory(4), WebSocketMessageType.Binary, true, CancellationToken.None);
                }
            });
        }

        private async Task serveClient(WebSocket socket, string room, uint conn)
        {
            _clients[conn] = socket;
            await socket.SendAsync("""{"type":"hello","ip":null,"ice":[]}"""u8.ToArray(), WebSocketMessageType.Text, true, CancellationToken.None);
            await read(socket, async (data, _) =>
            {
                var frame = new byte[data.Length + 4];
                BinaryPrimitives.WriteUInt32BigEndian(frame, conn);
                data.CopyTo(frame, 4);
                await toHost(room, frame, WebSocketMessageType.Binary);
            });
            await toHost(room, JsonSerializer.SerializeToUtf8Bytes(new { type = "close", conn }), WebSocketMessageType.Text);
        }

        private async Task toHost(string room, byte[] data, WebSocketMessageType type)
        {
            await _toHost.WaitAsync();
            try
            {
                if (_hosts.TryGetValue(room, out var host))
                {
                    await host.SendAsync(data, type, true, CancellationToken.None);
                }
            }
            catch (Exception exception) when (exception is WebSocketException or ObjectDisposedException or InvalidOperationException)
            {
            }
            finally
            {
                _toHost.Release();
            }
        }

        private static async Task read(WebSocket socket, Func<byte[], bool, Task> handle)
        {
            var buffer = new byte[1024 * 1024];
            var length = 0;
            try
            {
                while (true)
                {
                    var result = await socket.ReceiveAsync(buffer.AsMemory(length), CancellationToken.None);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        return;
                    }

                    length += result.Count;
                    if (result.EndOfMessage)
                    {
                        await handle(buffer[..length], result.MessageType == WebSocketMessageType.Text);
                        length = 0;
                    }
                }
            }
            catch (Exception exception) when (exception is WebSocketException or ObjectDisposedException or OperationCanceledException)
            {
            }
        }

        public void Dispose() => _listener.Close();
    }
}
