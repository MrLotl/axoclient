using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using AxoClient.App;
using AxoClient.App.Bridge;
using AxoClient.Common;

namespace AxoClient.Tests
{
    public class BrowserBridgeTests : IAsyncLifetime
    {
        private readonly TestServices _services = new();
        private UiServer _server = null!;
        private BrowserSessions _sessions = null!;
        private MessageRouter _router = null!;
        private readonly ConcurrentQueue<string> _window = new();

        public async Task InitializeAsync()
        {
            _server = await _services.Get<UiServer>();
            _sessions = await _services.Get<BrowserSessions>();
            _router = new MessageRouter(message =>
            {
                _window.Enqueue(message);
                return Task.CompletedTask;
            }, await _services.Get<IJsonHelper>(), await _services.Get<IAppLog>(), await _services.Get<IExceptionHelper>());
            _router.On("test.echo", () => Task.FromResult<object?>(new { value = 42 }));
            await _sessions.Attach(_router);
            await _server.Start();
        }

        public Task DisposeAsync()
        {
            _server.Dispose();
            return Task.CompletedTask;
        }

        private async Task<ClientWebSocket> connect(string token, string? origin = null)
        {
            var socket = new ClientWebSocket();
            socket.Options.SetRequestHeader("Origin", origin ?? $"http://127.0.0.1:{_server.Port}");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{_server.Port}/bridge?token={token}"), timeout.Token);
            return socket;
        }

        private async Task<JsonElement> next(ClientWebSocket socket)
        {
            var buffer = new byte[64 * 1024];
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
            return JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, result.Count)).RootElement.Clone();
        }

        [Fact]
        public async Task RepliesGoOnlyToTheAskingBrowser()
        {
            using var socket = await connect(await _sessions.Token());
            await socket.SendAsync(Encoding.UTF8.GetBytes("""{"id":7,"type":"test.echo","data":null}"""), WebSocketMessageType.Text, true, CancellationToken.None);

            var reply = await next(socket);

            Assert.Equal("reply", reply.GetProperty("kind").GetString());
            Assert.Equal(7, reply.GetProperty("id").GetInt32());
            Assert.Equal(42, reply.GetProperty("data").GetProperty("value").GetInt32());
            Assert.Empty(_window);
        }

        [Fact]
        public async Task EventsReachWindowAndBrowser()
        {
            using var socket = await connect(await _sessions.Token());
            await socket.SendAsync(Encoding.UTF8.GetBytes("""{"id":1,"type":"test.echo","data":null}"""), WebSocketMessageType.Text, true, CancellationToken.None);
            await next(socket);

            _router.Emit("test.event", new { ok = true });

            var message = await next(socket);
            Assert.Equal("test.event", message.GetProperty("type").GetString());
            Assert.Single(_window);
        }

        [Fact]
        public async Task RejectsWrongTokenAndForeignOrigin()
        {
            await Assert.ThrowsAsync<WebSocketException>(() => connect("falsch"));
            await Assert.ThrowsAsync<WebSocketException>(async () => await connect(await _sessions.Token(), "https://example.com"));
        }
    }
}
