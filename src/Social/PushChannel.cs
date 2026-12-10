using System.Net.WebSockets;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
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

        public Task Start()
        {
            lock (_lock)
            {
                _ = _cancellation?.CancelAsync();
                _cancellation = null;
                if (!Client.CanUse)
                {
                    return Task.CompletedTask;
                }

                _cancellation = new CancellationTokenSource();
                _ = Run("/push", _cancellation.Token);
            }

            return Task.CompletedTask;
        }

        public Task Stop()
        {
            lock (_lock)
            {
                _ = _cancellation?.CancelAsync();
                _cancellation = null;
            }

            return Task.CompletedTask;
        }

        protected override Task OnConnected(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            _socket = socket;
            ConnectionChanged?.Invoke();
            return Task.CompletedTask;
        }

        protected override Task OnDisconnected(ClientWebSocket socket)
        {
            if (_socket == socket)
            {
                _socket = null;
                ConnectionChanged?.Invoke();
            }

            return Task.CompletedTask;
        }

        protected override Task OnMessage(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type))
                {
                    return Task.CompletedTask;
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

            return Task.CompletedTask;
        }
    }
}
