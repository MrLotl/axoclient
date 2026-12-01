using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>
    /// Echtzeit-Kanal zum Online-Service (<c>/v2/live</c>): solange auf einem Server gespielt wird, eine WebSocket-Verbindung
    /// in den Raum dieses Servers. Darüber laufen Emotes zwischen AxoClient-Spielern – ohne Mod oder Plugin auf dem Server –
    /// und die Infos einer offenen Welt (Version, Mods) für Freunde, die nachjoinen wollen.
    /// </summary>
    public sealed partial class LiveChannel : ServiceChannel, ILiveChannel
    {
        private readonly IJsonHelper _jsonHelper;
        private readonly Lock _lock = new();
        private string? _server;
        private CancellationTokenSource? _cancellation;
        private ClientWebSocket? _socket;

        public LiveChannel(IOnlineClient client, IJsonHelper jsonHelper, IAppLog appLog, IAppInfo appInfo)
            : base(client, appLog, appInfo)
        {
            _jsonHelper = jsonHelper;
        }

        /// <summary>
        /// Ein anderer Spieler im selben Raum spielt ein Emote (UUID ohne Bindestriche, Emote-ID oder null = Abbruch). Bei eigenen
        /// Emotes (<c>c_…</c>) kommt die Animation (JSON-Text) und ihr Name darin mit.
        /// </summary>
        public event Action<RemoteEmote>? EmoteReceived;

        /// <summary>Gastgeber einer offenen Welt im selben Raum: Version, Loader und Mods (für "fehlende Mods").</summary>
        public event Action<string, JsonElement>? WorldReceived;

        /// <summary>Welt-Infos, die beim nächsten Verbinden gleich wieder gesendet werden (eigene offene Welt).</summary>
        private string? _worldMessage;

        protected override string ChannelName => "Echtzeit-Kanal";

        /// <summary>Server, auf dem gerade gespielt wird (oder null): wechselt bei Bedarf den Raum.</summary>
        public void SetServer(string? address)
        {
            lock (_lock)
            {
                if (string.Equals(address, _server, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                _server = address;
                _cancellation?.Cancel();
                _cancellation = null;
                if (address == null || !Client.CanUse)
                {
                    return;
                }

                _cancellation = new CancellationTokenSource();
                _ = Run(pathOf(address, peek: false), _cancellation.Token);
            }
        }

        private string pathOf(string server, bool peek) => $"/live?server={Uri.EscapeDataString(server)}{(peek ? "&peek=1" : "")}";

        /// <summary>
        /// Eigenes Emote an alle anderen im Raum (null = abbrechen). Eigene Emotes (<c>c_…</c>) schicken ihre Animation mit, damit
        /// andere sie ohne Import sehen. Ohne Verbindung passiert nichts.
        /// </summary>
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

        /// <summary>Eigene offene Welt bekannt machen (Version, Loader, Mods) oder mit <c>null</c> zurückziehen.</summary>
        public async Task SendWorld(object? worldInfo)
        {
            var message = JsonSerializer.Serialize(new { type = "world", info = worldInfo }, _jsonHelper.Compact);
            _worldMessage = worldInfo == null ? null : message;
            if (_socket is { State: WebSocketState.Open } socket)
            {
                await SendText(socket, message, CancellationToken.None);
            }
        }

        /// <summary>
        /// Schaut kurz in den Raum einer Adresse (ohne selbst etwas zu senden) und liefert die Welt-Infos des Gastgebers.
        /// Nur <paramref name="host"/> (der Freund, dem man nachjoint) zählt: sonst könnte jeder im Raum falsche Mods vorschlagen.
        /// </summary>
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
                using var socket = await Connect(pathOf(address, peek: true), timeout.Token);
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

                    if (worldOf(text, host) is { } worldInfo)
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

        /// <summary>Welt-Infos aus einer Nachricht, wenn sie vom erwarteten Gastgeber stammt.</summary>
        internal JsonElement? worldOf(string text, string host)
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                   && root.TryGetProperty("type", out var type) && type.GetString() == "world"
                   && root.TryGetProperty("uuid", out var uuid) && uuid.ValueKind == JsonValueKind.String
                   && string.Equals(uuid.GetString(), host.Replace("-", ""), StringComparison.OrdinalIgnoreCase)
                   && root.TryGetProperty("info", out var worldInfo) && worldInfo.ValueKind == JsonValueKind.Object
                ? worldInfo.Clone()
                : null;
        }

        protected override async Task OnConnected(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            _socket = socket;
            if (_worldMessage is { } world)
            {
                await SendText(socket, world, cancellationToken);
            }
        }

        protected override void OnDisconnected(ClientWebSocket socket)
        {
            if (_socket == socket)
            {
                _socket = null;
            }
        }

        protected override void OnMessage(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                var type = root.GetProperty("type").GetString();
                var uuid = root.GetProperty("uuid").GetString();
                if (uuid is not { Length: 32 } || !uuid.All(Uri.IsHexDigit))
                {
                    return;
                }

                if (type == "world" && root.TryGetProperty("info", out var worldInfo) && worldInfo.ValueKind == JsonValueKind.Object)
                {
                    WorldReceived?.Invoke(uuid, worldInfo.Clone());
                    return;
                }
                if (type != "emote")
                {
                    return;
                }

                var emote = root.TryGetProperty("emote", out var emoteElement) && emoteElement.ValueKind == JsonValueKind.String ? emoteElement.GetString() : null;
                if (emote != null && !emoteId().IsMatch(emote))
                {
                    return;
                }

                string? otherAnimation = null, animation = null;
                if (emote != null && emote.StartsWith("c_", StringComparison.Ordinal))
                {
                    otherAnimation = root.TryGetProperty("anim", out var animationElement) && animationElement.ValueKind == JsonValueKind.String ? animationElement.GetString() : null;
                    animation = root.TryGetProperty("animation", out var rootValue) && rootValue.ValueKind == JsonValueKind.String ? rootValue.GetString() : null;
                    if (otherAnimation is not { Length: > 0 and <= EmoteLibrary.MaxAnimationChars })
                    {
                        return;
                    }
                    // Nur gültiges JSON weiterreichen; geprüft wird beim Empfänger
                    using var check = JsonDocument.Parse(otherAnimation);
                    if (check.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        return;
                    }
                }
                EmoteReceived?.Invoke(new RemoteEmote(uuid, emote, otherAnimation, animation));
            }
            catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
            {
            }
        }

        public ValueTask DisposeAsync()
        {
            SetServer(null);
            return ValueTask.CompletedTask;
        }

        [GeneratedRegex("^[a-z0-9_]{1,32}$")]
        private partial Regex emoteId();
    }
}
