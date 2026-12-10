using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    public sealed partial class LiveChannel : ServiceChannel, ILiveChannel
    {
        private readonly IJsonHelper _jsonHelper;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private string? _server;
        private CancellationTokenSource? _cancellation;
        private ClientWebSocket? _socket;

        public LiveChannel(IOnlineClient client, IJsonHelper jsonHelper, IAppLog appLog, IAppInfo appInfo)
            : base(client, appLog, appInfo)
        {
            _jsonHelper = jsonHelper;
        }

        public event Action<RemoteEmote>? EmoteReceived;

        public event Action<string, JsonElement>? WorldReceived;

        private string? _worldMessage;

        protected override string ChannelName => "Echtzeit-Kanal";

        public async Task SetServer(string? address)
        {
            await _gate.WaitAsync();
            try
            {
                if (string.Equals(address, _server, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                _server = address;
                if (_cancellation != null)
                {
                    await _cancellation.CancelAsync();
                }

                _cancellation = null;
                if (address == null || !Client.CanUse)
                {
                    return;
                }

                _cancellation = new CancellationTokenSource();
                _ = Run(await pathOf(address, peek: false), _cancellation.Token);
            }
            finally
            {
                _gate.Release();
            }
        }

        private Task<string> pathOf(string server, bool peek) => Task.FromResult($"/live?server={Uri.EscapeDataString(server)}{(peek ? "&peek=1" : "")}");

        public async Task SendEmote(string? emote, string? otherAnimation = null, string? animation = null)
        {
            if (emote != null && !emoteId().IsMatch(emote))
            {
                return;
            }

            var socket = _socket;
            if (socket is not { State: WebSocketState.Open })
            {
                return;
            }

            var message = emote != null && emote.StartsWith("c_", StringComparison.Ordinal)
                ? otherAnimation is { Length: > 0 and <= EmoteLibrary.MaxAnimationChars }
                    ? JsonSerializer.Serialize(new { type = "emote", emote, anim = otherAnimation, animation = animation ?? "default" }, _jsonHelper.Compact)
                    : null
                : JsonSerializer.Serialize(new { type = "emote", emote }, _jsonHelper.Compact);
            if (message != null)
            {
                await SendText(socket, message, CancellationToken.None);
            }
        }

        public async Task SendWorld(object? worldInfo)
        {
            var message = JsonSerializer.Serialize(new { type = "world", info = worldInfo }, _jsonHelper.Compact);
            _worldMessage = worldInfo == null ? null : message;
            if (_socket is { State: WebSocketState.Open } socket)
            {
                await SendText(socket, message, CancellationToken.None);
            }
        }

        public async Task<JsonElement?> PeekWorld(string address, string host, TimeSpan wait, CancellationToken cancellationToken)
        {
            if (!Client.CanUse)
            {
                return null;
            }

            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(wait + TimeSpan.FromSeconds(4));
                using var socket = await Connect(await pathOf(address, peek: true), timeout.Token);
                var deadline = DateTimeOffset.UtcNow + wait;
                while (socket.State == WebSocketState.Open && DateTimeOffset.UtcNow < deadline)
                {
                    using var once = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                    once.CancelAfter(deadline - DateTimeOffset.UtcNow);
                    string? text;
                    try
                    {
                        text = await ReceiveText(socket, once.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    if (text == null)
                    {
                        break;
                    }

                    if (await worldOf(text, host) is { } worldInfo)
                    {
                        return worldInfo;
                    }
                }
                return null;
            }
            catch (Exception exception) when (exception is WebSocketException or HttpRequestException or IOException or AxoException
                                           or OperationCanceledException or JsonException or InvalidOperationException)
            {
                return null;
            }
        }

        internal Task<JsonElement?> worldOf(string text, string host)
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            return Task.FromResult<JsonElement?>(root.ValueKind == JsonValueKind.Object
                   && root.TryGetProperty("type", out var type) && type.GetString() == "world"
                   && root.TryGetProperty("uuid", out var uuid) && uuid.ValueKind == JsonValueKind.String
                   && string.Equals(uuid.GetString(), host.Replace("-", ""), StringComparison.OrdinalIgnoreCase)
                   && root.TryGetProperty("info", out var worldInfo) && worldInfo.ValueKind == JsonValueKind.Object
                ? worldInfo.Clone()
                : null);
        }

        protected override async Task OnConnected(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            _socket = socket;
            if (_worldMessage is { } world)
            {
                await SendText(socket, world, cancellationToken);
            }
        }

        protected override Task OnDisconnected(ClientWebSocket socket)
        {
            if (_socket == socket)
            {
                _socket = null;
            }

            return Task.CompletedTask;
        }

        protected override Task OnMessage(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return Task.CompletedTask;
                }

                var type = root.GetProperty("type").GetString();
                var uuid = root.GetProperty("uuid").GetString();
                if (uuid is not { Length: 32 } || !uuid.All(Uri.IsHexDigit))
                {
                    return Task.CompletedTask;
                }

                if (type == "world" && root.TryGetProperty("info", out var worldInfo) && worldInfo.ValueKind == JsonValueKind.Object)
                {
                    WorldReceived?.Invoke(uuid, worldInfo.Clone());
                    return Task.CompletedTask;
                }
                if (type != "emote")
                {
                    return Task.CompletedTask;
                }

                var emote = root.TryGetProperty("emote", out var emoteElement) && emoteElement.ValueKind == JsonValueKind.String ? emoteElement.GetString() : null;
                if (emote != null && !emoteId().IsMatch(emote))
                {
                    return Task.CompletedTask;
                }

                string? otherAnimation = null, animation = null;
                if (emote != null && emote.StartsWith("c_", StringComparison.Ordinal))
                {
                    otherAnimation = root.TryGetProperty("anim", out var animationElement) && animationElement.ValueKind == JsonValueKind.String ? animationElement.GetString() : null;
                    animation = root.TryGetProperty("animation", out var rootValue) && rootValue.ValueKind == JsonValueKind.String ? rootValue.GetString() : null;
                    if (otherAnimation is not { Length: > 0 and <= EmoteLibrary.MaxAnimationChars })
                    {
                        return Task.CompletedTask;
                    }
                    using var check = JsonDocument.Parse(otherAnimation);
                    if (check.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        return Task.CompletedTask;
                    }
                }
                EmoteReceived?.Invoke(new RemoteEmote(uuid, emote, otherAnimation, animation));
            }
            catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
            {
            }

            return Task.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            await SetServer(null);
        }

        [GeneratedRegex("^[a-z0-9_]{1,32}$")]
        private partial Regex emoteId();
    }
}
