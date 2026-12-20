using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.Remote.Security;

namespace AxoClient.Tests
{
    public class RemoteTests
    {
        private static readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);

        [Fact]
        public void Pairing_code_forgives_typing_but_not_wrong_codes()
        {
            var code = new PairingCode("0123456789ABCDEF");
            Assert.Equal("0123-4567-89AB-CDEF", code.Display);
            Assert.Equal(code, PairingCode.Parse(" oi23-4567 89ab-cdef "));
            Assert.Null(PairingCode.Parse("0123-4567-89AB-CDE"));
            Assert.Null(PairingCode.Parse("0123-4567-89AB-CDEU"));
            Assert.Null(PairingCode.Parse(null));

            var created = PairingCode.Create();
            Assert.Equal(created, PairingCode.Parse(created.Display));
            // Der Dienst kennt Raum und Raumschlüssel. Das Geheimnis muss davon verschieden sein.
            Assert.NotEqual(created.Secret, created.Room.Key);
            Assert.NotEqual(Convert.ToHexStringLower(created.Secret), created.Room.Room);
        }

        private static (SecureSession Client, SecureSession Host) connect()
        {
            using var handshake = new SecureHandshake("pc");
            var accepted = SecureHandshake.Accept(handshake.CreateHello(), id => id == "pc" ? _secret : null)!.Value;
            return (handshake.Finish(accepted.Answer, _secret)!, accepted.Session);
        }

        [Fact]
        public void Session_carries_messages_of_any_size_both_ways()
        {
            var (client, host) = connect();
            foreach (var text in new[] { "", "hallo äöü", new string('x', 400_000) })
            {
                Assert.Equal(text, client.Seal(text).Select(part => host.Open(part)).ToList()[^1]);
                Assert.Equal(text, host.Seal(text).Select(part => client.Open(part)).ToList()[^1]);
            }
        }

        [Fact]
        public void Session_rejects_changed_repeated_and_reordered_messages()
        {
            var (client, host) = connect();
            var changed = client.Seal("stop").Single();
            changed[0] ^= 1;
            Assert.ThrowsAny<CryptographicException>(() => host.Open(changed));

            (client, host) = connect();
            var first = client.Seal("eins").Single();
            var second = client.Seal("zwei").Single();
            Assert.Equal("eins", host.Open(first));
            Assert.ThrowsAny<CryptographicException>(() => host.Open(first));

            (client, host) = connect();
            _ = client.Seal("eins").Single();
            Assert.ThrowsAny<CryptographicException>(() => host.Open(client.Seal("zwei").Single()));
            // Eine eigene Nachricht zurückgespiegelt gilt nicht als Antwort.
            Assert.ThrowsAny<CryptographicException>(() => client.Open(second));
        }

        [Fact]
        public void Handshake_fails_without_the_secret()
        {
            using var handshake = new SecureHandshake("pc");
            var hello = handshake.CreateHello();
            Assert.Null(SecureHandshake.Accept(hello, _ => null));
            Assert.Null(SecureHandshake.Accept("kein json"u8.ToArray(), _ => _secret));

            // Jemand dazwischen, der das Geheimnis nicht kennt, kann sich nicht als Server ausgeben.
            var forged = SecureHandshake.Accept(hello, _ => new byte[32])!.Value;
            Assert.Null(handshake.Finish(forged.Answer, _secret));
        }

        [Fact]
        public async Task Link_and_listener_talk_through_the_relay()
        {
            using var relay = new TestRelay();
            using var stop = new CancellationTokenSource();
            var room = RoomKey.Create();
            var jsonHelper = new JsonHelper();
            var appLog = new AppLog(new LogRedactor());
            var connected = new TaskCompletionSource();
            var gone = new TaskCompletionSource();
            var router = new MessageRouter(_ => Task.CompletedTask, jsonHelper, appLog, new ExceptionHelper(new LogRedactor()));
            router.On("echo", () => Task.FromResult<object?>(new { text = new string('a', 300_000) }));
            router.On("fail", () => throw new AxoException("servers.notFound"));
            HostPeer? peer = null;
            var listener = new HostListener(relay.Url, room, id => id == "pc" ? _secret : null, appLog)
            {
                Connected = () => connected.TrySetResult(),
                Ready = ready => peer = ready,
                Gone = _ => gone.TrySetResult(),
                Received = (sender, text) => router.Handle(text, sender.Send)
            };
            var running = listener.Run(stop.Token);
            await connected.Task.WaitAsync(TimeSpan.FromSeconds(10));

            var events = new TaskCompletionSource<string>();
            var link = await RemoteLink.Connect(relay.Url, room.Room, null, "pc", _secret, CancellationToken.None);
            link.EventReceived += (type, _) => events.TrySetResult(type);
            Assert.Equal(300_000, (await link.Call("echo", null)).GetProperty("text").GetString()!.Length);
            Assert.Equal("servers.notFound", (await Assert.ThrowsAsync<AxoException>(() => link.Call("fail", null))).Code);
            Assert.Equal("errors.unknownMessage", (await Assert.ThrowsAsync<AxoException>(() => link.Call("gibtsnicht", null))).Code);

            await peer!.Send(JsonSerializer.Serialize(new { kind = "event", type = "servers.changed", data = (object?)null }));
            Assert.Equal("servers.changed", await events.Task.WaitAsync(TimeSpan.FromSeconds(10)));

            // Ein anderes Geheimnis oder eine unbekannte Kennung kommt nicht hinein.
            Assert.Equal("remote.refused", (await Assert.ThrowsAsync<AxoException>(() =>
                RemoteLink.Connect(relay.Url, room.Room, null, "pc", new byte[32], CancellationToken.None))).Code);
            Assert.Equal("remote.refused", (await Assert.ThrowsAsync<AxoException>(() =>
                RemoteLink.Connect(relay.Url, room.Room, null, "fremd", _secret, CancellationToken.None))).Code);

            await link.Close();
            await gone.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await stop.CancelAsync();
            await running;
        }

        // Verhält sich wie service/src/remote-room.js für einen Raum.
        private sealed class TestRelay : IDisposable
        {
            private readonly HttpListener _listener = new();
            private readonly ConcurrentDictionary<uint, WebSocket> _clients = new();
            private readonly SemaphoreSlim _toHost = new(1, 1);
            private WebSocket? _host;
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
                        _ = context.Request.QueryString["role"] == "host" ? serveHost(socket) : serveClient(socket, (uint)Interlocked.Increment(ref _next));
                    }
                }
                catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
                {
                }
            }

            private async Task serveHost(WebSocket socket)
            {
                _host = socket;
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

            private async Task serveClient(WebSocket socket, uint conn)
            {
                _clients[conn] = socket;
                await read(socket, async (data, _) =>
                {
                    var frame = new byte[data.Length + 4];
                    BinaryPrimitives.WriteUInt32BigEndian(frame, conn);
                    data.CopyTo(frame, 4);
                    await toHost(frame, WebSocketMessageType.Binary);
                });
                await toHost(JsonSerializer.SerializeToUtf8Bytes(new { type = "close", conn }), WebSocketMessageType.Text);
            }

            private async Task toHost(byte[] data, WebSocketMessageType type)
            {
                await _toHost.WaitAsync();
                try
                {
                    await _host!.SendAsync(data, type, true, CancellationToken.None);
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
}
