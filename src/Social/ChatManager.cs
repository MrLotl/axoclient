using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>Nachrichten unter Freunden und in der Gruppe. Neue kommen über den Push-Kanal, sonst beim nächsten Abgleich als Zahl.</summary>
    public sealed class ChatManager : IChatManager
    {
        private const string NotificationPrefix = "chat:";
        private readonly IOnlineClient _client;
        private readonly ISocialService _social;
        private readonly INotificationManager _notifications;
        private readonly IEventHub _events;
        private readonly IUuidHelper _uuidHelper;
        private readonly IAppLog _appLog;
        private readonly Lock _lock = new();
        private Dictionary<string, int> _unread = [];
        private int _unreadParty;

        public ChatManager(
            IOnlineClient client,
            ISocialService social,
            IPushChannel push,
            INotificationManager notifications,
            IEventHub events,
            IUuidHelper uuidHelper,
            IAppLog appLog)
        {
            _client = client;
            _social = social;
            _notifications = notifications;
            _events = events;
            _uuidHelper = uuidHelper;
            _appLog = appLog;
            push.ChatReceived += onReceived;
            social.Synced += onSynced;
            social.Reset += onReset;
        }

        public UnreadChats Unread
        {
            get
            {
                lock (_lock)
                {
                    return new UnreadChats(new Dictionary<string, int>(_unread), _unreadParty);
                }
            }
        }

        public async Task<ChatPage> Load(string? friend, long? before, CancellationToken cancellationToken)
        {
            var path = pathOf(friend) + (before is { } beforeId ? $"?before={beforeId}" : "");
            return await _client.Send<ChatPage>(HttpMethod.Get, path, cancellationToken: cancellationToken) ?? new ChatPage([], false);
        }

        public async Task<ChatMessage> Send(string? friend, string text, CancellationToken cancellationToken)
        {
            var message = await _client.Send<ChatMessage>(HttpMethod.Post, pathOf(friend), new { text }, cancellationToken)
                          ?? throw new AxoException("service.error");
            await MarkRead(friend, cancellationToken);
            return message;
        }

        public async Task MarkRead(string? friend, CancellationToken cancellationToken)
        {
            var key = friend == null ? "party" : _uuidHelper.RequireUuid(friend);
            bool hadUnread;
            lock (_lock)
            {
                hadUnread = friend == null ? _unreadParty > 0 : _unread.ContainsKey(key);
                if (friend == null)
                {
                    _unreadParty = 0;
                }
                else
                {
                    _unread.Remove(key);
                }
            }
            _notifications.RemoveByPrefix(NotificationPrefix + key);
            if (!hadUnread)
            {
                return;
            }

            publishUnread();
            try
            {
                await _client.Send(HttpMethod.Post, pathOf(friend) + "/read", new { }, cancellationToken);
            }
            catch (AxoException exception)
            {
                _appLog.Info($"Nachrichten als gelesen melden: {exception.Message}");
            }
        }

        private string pathOf(string? friend) => friend == null ? "/party/chat" : "/chat/" + _uuidHelper.RequireUuid(friend);

        private void onReceived(ChatEvent chatEvent)
        {
            _events.Publish("chat.message", chatEvent);
            if (chatEvent.Message.Sender == _social.Me?.Uuid)
            {
                return;
            }

            lock (_lock)
            {
                if (chatEvent.Friend is { } friend)
                {
                    _unread[friend] = _unread.GetValueOrDefault(friend) + 1;
                }
                else
                {
                    _unreadParty++;
                }
            }
            publishUnread();
            var key = chatEvent.Friend ?? "party";
            _notifications.Add("chatMessage",
                new TextRef(chatEvent.Friend != null ? "notifications.chatMessage" : "notifications.partyMessage",
                    ("name", chatEvent.Message.Name), ("text", shorten(chatEvent.Message.Text))),
                new() { ["chat"] = key }, NotificationPrefix + key);
        }

        private string shorten(string text)
        {
            var line = text.ReplaceLineEndings(" ");
            return line.Length <= 120 ? line : line[..119] + "…";
        }

        private void onSynced(SyncResponse sync)
        {
            if (sync.Unread is not { } unread)
            {
                return;
            }

            bool changed;
            lock (_lock)
            {
                changed = _unreadParty != unread.Party || _unread.Count != unread.Friends.Count
                          || _unread.Any(entry => unread.Friends.GetValueOrDefault(entry.Key) != entry.Value);
                _unread = new Dictionary<string, int>(unread.Friends);
                _unreadParty = unread.Party;
            }
            if (changed)
            {
                publishUnread();
            }
        }

        private void onReset()
        {
            lock (_lock)
            {
                _unread = [];
                _unreadParty = 0;
            }
            _notifications.RemoveByPrefix(NotificationPrefix);
            publishUnread();
        }

        private void publishUnread() => _events.Publish("chat.unread", Unread);
    }
}
