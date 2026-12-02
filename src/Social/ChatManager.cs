using System.Text.Json;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>
    /// Nachrichten unter Freunden und in der Gruppe, Ende-zu-Ende verschlüsselt (siehe <see cref="ChatCrypto"/>). Der
    /// Dienst speichert und verteilt nur, was er nicht lesen kann. Neue Nachrichten kommen über den Push-Kanal, sonst beim
    /// nächsten Abgleich als Zahl.
    /// </summary>
    public sealed class ChatManager : IChatManager
    {
        private const string NotificationPrefix = "chat:";
        private readonly IOnlineClient _client;
        private readonly ISocialService _social;
        private readonly IPartyManager _party;
        private readonly ChatKeys _keys;
        private readonly IChatCrypto _crypto;
        private readonly ISealedContent _sealed;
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
            IPartyManager party,
            ChatKeys keys,
            IChatCrypto crypto,
            ISealedContent sealedContent,
            IPushChannel push,
            INotificationManager notifications,
            IEventHub events,
            IUuidHelper uuidHelper,
            IAppLog appLog)
        {
            _client = client;
            _social = social;
            _party = party;
            _keys = keys;
            _crypto = crypto;
            _sealed = sealedContent;
            _notifications = notifications;
            _events = events;
            _uuidHelper = uuidHelper;
            _appLog = appLog;
            push.ChatReceived += chatEvent => _ = onReceived(chatEvent);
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
            await uploadQuietly();
            var page = await loadRaw(friend, before, cancellationToken);
            var channel = channelOf(friend);
            var messages = new List<ChatMessage>(page.Messages.Count);
            foreach (var message in page.Messages)
            {
                messages.Add((await open(message, channel, cancellationToken)).Message);
            }
            return new ChatPage(messages, page.More);
        }

        public async Task<ChatMessage> Send(string? friend, string text, CancellationToken cancellationToken)
        {
            text = _crypto.Clean(text);
            if (text.Length == 0)
            {
                throw new AxoException("service.invalid_request");
            }
            if (text.Length > _crypto.MaxTextLength)
            {
                throw new AxoException("service.message_too_long");
            }

            var channel = channelOf(friend);
            IReadOnlyCollection<string> members = friend == null
                ? (_party.Current ?? throw new AxoException("service.no_party")).Members.Select(member => member.Uuid).ToList()
                : [_uuidHelper.RequireUuid(friend)];
            var (envelope, withoutKeys) = await _sealed.Seal(channel, text, members, cancellationToken);
            if (friend != null && withoutKeys.Count > 0)
            {
                // Der Freund hat AxoClient seit der Verschlüsselung noch nicht geöffnet
                var name = _social.Friends.FirstOrDefault(entry => entry.Uuid == withoutKeys[0])?.Name ?? "?";
                throw new AxoException("chat.noKeys", new() { ["name"] = name });
            }

            var sent = await _client.Send<EncryptedChatMessage>(HttpMethod.Post, pathOf(friend), new { envelope }, cancellationToken)
                       ?? throw new AxoException("service.error");
            await MarkRead(friend, cancellationToken);
            return new ChatMessage(sent.Id, sent.Sender, sent.Name, text, sent.Created);
        }

        public async Task<IReadOnlyList<object>> Evidence(string friend, CancellationToken cancellationToken)
        {
            var page = await loadRaw(friend, null, cancellationToken);
            var channel = channelOf(friend);
            var evidence = new List<object>();
            foreach (var message in page.Messages)
            {
                if ((await open(message, channel, cancellationToken)).Payload is { } payload)
                {
                    evidence.Add(new { id = message.Id, text = payload.Text, ts = payload.Timestamp, kid = payload.Kid, sig = payload.Signature });
                }
            }
            return evidence;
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

        private async Task<EncryptedChatPage> loadRaw(string? friend, long? before, CancellationToken cancellationToken)
        {
            var path = pathOf(friend) + (before is { } beforeId ? $"?before={beforeId}" : "");
            return await _client.Send<EncryptedChatPage>(HttpMethod.Get, path, cancellationToken: cancellationToken) ?? new EncryptedChatPage([], false);
        }

        /// <summary>Entschlüsselt und prüft den Absender. Was sich nicht öffnen lässt, bleibt sichtbar, aber als solches markiert.</summary>
        private async Task<(ChatMessage Message, ChatPayload? Payload)> open(EncryptedChatMessage message, string channel,
            CancellationToken cancellationToken)
        {
            if (message.Envelope is not { ValueKind: JsonValueKind.Object } envelope)
            {
                return (new ChatMessage(message.Id, message.Sender, message.Name, message.Text ?? "", message.Created, ChatSecurity.Plain), null);
            }

            var opened = await _sealed.Open(envelope, channel, message.Sender, cancellationToken);
            return (new ChatMessage(message.Id, message.Sender, message.Name, opened.Text ?? "", message.Created, opened.Security), opened.Payload);
        }

        private string channelOf(string? friend)
        {
            if (friend != null)
            {
                return _crypto.DirectChannel(_keys.Me, _uuidHelper.RequireUuid(friend));
            }

            return _crypto.PartyChannel(_party.Current?.Id ?? throw new AxoException("service.no_party"));
        }

        private string pathOf(string? friend) => friend == null ? "/party/chat" : "/chat/" + _uuidHelper.RequireUuid(friend);

        private async Task onReceived(EncryptedChatEvent encrypted)
        {
            ChatEvent chatEvent;
            try
            {
                var channel = encrypted.Friend is { } friend
                    ? _crypto.DirectChannel(_keys.Me, _uuidHelper.RequireUuid(friend))
                    : _crypto.PartyChannel(encrypted.Party ?? _party.Current?.Id ?? "");
                chatEvent = new ChatEvent(encrypted.Friend, encrypted.Party, (await open(encrypted.Message, channel, CancellationToken.None)).Message);
            }
            catch (Exception exception) when (exception is AxoException or InvalidOperationException)
            {
                _appLog.Warn("Neue Nachricht nicht lesbar", exception);
                return;
            }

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
            // Unlesbare Nachrichten tauchen ohne Text in der Benachrichtigung auf
            var preview = chatEvent.Message.Security == ChatSecurity.Unreadable ? "…" : shorten(chatEvent.Message.Text);
            _notifications.Add("chatMessage",
                new TextRef(chatEvent.Friend != null ? "notifications.chatMessage" : "notifications.partyMessage",
                    ("name", chatEvent.Message.Name), ("text", preview)),
                new() { ["chat"] = key }, NotificationPrefix + key);
        }

        private string shorten(string text)
        {
            var line = text.ReplaceLineEndings(" ");
            return line.Length <= 120 ? line : line[..119] + "…";
        }

        private void onSynced(SyncResponse sync)
        {
            // Bei Gelegenheit die eigenen Schlüssel hinterlegen, damit Freunde schon schreiben können
            _ = uploadQuietly();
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

        private async Task uploadQuietly()
        {
            try
            {
                await _keys.EnsureUploaded(CancellationToken.None);
            }
            catch (Exception exception) when (exception is AxoException or HttpRequestException or InvalidOperationException)
            {
                _appLog.Info($"Chat-Schlüssel hinterlegen: {exception.Message}");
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
