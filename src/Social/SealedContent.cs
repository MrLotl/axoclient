using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>Verschlüsseln und Entschlüsseln mit den geprüften Schlüsseln aus <see cref="ChatKeys"/>.</summary>
    public sealed class SealedContent : ISealedContent
    {
        private readonly ChatKeys _keys;
        private readonly IChatCrypto _crypto;
        private readonly IAppLog _appLog;

        public SealedContent(ChatKeys keys, IChatCrypto crypto, IAppLog appLog)
        {
            _keys = keys;
            _crypto = crypto;
            _appLog = appLog;
        }

        public async Task<SealResult> Seal(string channel, string text, IReadOnlyCollection<string> uuids, CancellationToken cancellationToken)
        {
            await _keys.EnsureUploaded(cancellationToken);
            var me = _keys.Me;
            var own = _keys.Own;
            var recipients = new Dictionary<string, byte[]> { [own.Kid] = own.AgreementSpki };
            var withoutKeys = new List<string>();
            foreach (var uuid in uuids.Append(me).Distinct())
            {
                var keys = await activeKeys(uuid, cancellationToken);
                if (keys.Count == 0 && uuid != me)
                {
                    withoutKeys.Add(uuid);
                }

                foreach (var key in keys)
                {
                    recipients.TryAdd(key.Kid, Convert.FromBase64String(key.Agreement));
                }
            }
            var envelope = _crypto.Seal(channel, me, text, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), own, recipients);
            return new SealResult(envelope, withoutKeys);
        }

        /// <summary>Aktive Schlüssel, notfalls frisch geladen; wer nicht abrufbar ist (z. B. nicht mehr befreundet), hat keine.</summary>
        private async Task<IReadOnlyList<DeviceKey>> activeKeys(string uuid, CancellationToken cancellationToken)
        {
            try
            {
                var keys = await _keys.KeysOf(uuid, refresh: false, cancellationToken);
                if (!keys.Any(key => key.Active))
                {
                    keys = await _keys.KeysOf(uuid, refresh: true, cancellationToken);
                }
                return keys.Where(key => key.Active).ToList();
            }
            catch (AxoException exception) when (exception.Code is "service.not_mutual" or "service.forbidden" or "service.blocked")
            {
                return [];
            }
        }

        public async Task<OpenedContent> Open(JsonElement envelope, string channel, string sender, CancellationToken cancellationToken)
        {
            ChatEnvelope? parsed;
            try
            {
                parsed = envelope.ValueKind == JsonValueKind.Object ? envelope.Deserialize<ChatEnvelope>() : null;
            }
            catch (JsonException)
            {
                parsed = null;
            }
            if (parsed?.K == null || _crypto.Open(parsed, channel, _keys.Own) is not { } payload)
            {
                return new OpenedContent(null, ChatSecurity.Unreadable, null);
            }

            var verified = await isFromSender(payload, channel, sender, cancellationToken);
            return new OpenedContent(payload.Text, verified ? ChatSecurity.Encrypted : ChatSecurity.Unverified, payload);
        }

        private async Task<bool> isFromSender(ChatPayload payload, string channel, string sender, CancellationToken cancellationToken)
        {
            try
            {
                var key = (await _keys.KeysOf(sender, refresh: false, cancellationToken)).FirstOrDefault(entry => entry.Kid == payload.Kid)
                          ?? (await _keys.KeysOf(sender, refresh: true, cancellationToken)).FirstOrDefault(entry => entry.Kid == payload.Kid);
                return key != null && _crypto.Verify(payload, channel, sender, Convert.FromBase64String(key.Signing));
            }
            catch (AxoException exception)
            {
                // Z. B. ein ehemaliges Gruppenmitglied, dessen Schlüssel man nicht mehr abrufen darf
                _appLog.Info($"Absender nicht prüfbar: {exception.Message}");
                return false;
            }
        }
    }
}
