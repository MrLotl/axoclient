using System.Net.WebSockets;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>
    /// Push-Verbindung (<c>/v2/push</c>): der Dienst meldet Anfragen, Einladungen, Statusänderungen und Nachrichten sofort.
    /// Der Launcher muss dann nur noch alle paar Minuten nachfragen.
    /// </summary>
    public sealed class PushChannel : ServiceChannel, IPushChannel
    {
        private readonly IJsonHelper _jsonHelper;
        private readonly Lock _lock = new();
        private CancellationTokenSource? _cancellation;
        private ClientWebSocket? _socket;

        public PushChannel(IOnlineClient client, IJsonHelper jsonHelper, IAppLog appLog, IAppInfo appInfo)
            : base(client, appLog, appInfo)
        {
            _jsonHelper = jsonHelper;
        }

        public bool Connected => _socket is { State: WebSocketState.Open };

        public event Action? ConnectionChanged;

        public event Action? SyncRequested;

        public event Action<PresenceUpdate>? PresenceChanged;

        public event Action<EncryptedChatEvent>? ChatReceived;

        protected override string ChannelName => "Push-Kanal";

        public void Start()
        {
            lock (_lock)
            {
                _cancellation?.Cancel();
                _cancellation = null;
                if (!Client.CanUse)
                {
                    return;
                }

                _cancellation = new CancellationTokenSource();
                _ = Run("/push", _cancellation.Token);
            }
        }

        public void Stop()
        {
            lock (_lock)
            {
                _cancellation?.Cancel();
                _cancellation = null;
            }
        }

        protected override Task OnConnected(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            _socket = socket;
            ConnectionChanged?.Invoke();
            return Task.CompletedTask;
        }

        protected override void OnDisconnected(ClientWebSocket socket)
        {
            if (_socket == socket)
            {
                _socket = null;
                ConnectionChanged?.Invoke();
            }
        }

        protected override void OnMessage(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type))
                {
                    return;
                }

                switch (type.GetString())
                {
                    case "sync":
                        SyncRequested?.Invoke();
                        break;
                    case "presence" when root.GetProperty("friend").Deserialize<PresenceUpdate>(_jsonHelper.Options) is { } update:
                        PresenceChanged?.Invoke(update);
                        break;
                    case "chat" when root.Deserialize<EncryptedChatEvent>(_jsonHelper.Options) is { Message: not null } chatEvent:
                        ChatReceived?.Invoke(chatEvent);
                        break;
                }
            }
            catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                AppLog.Warn("Push-Nachricht nicht lesbar", exception);
            }
        }
    }
}
