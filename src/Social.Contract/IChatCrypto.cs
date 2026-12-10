using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IChatCrypto
    {
        int MaxTextLength { get; }

        Task<string> KeyId(byte[] agreementSpki);

        Task<string> SignedText(string channel, string sender, long timestamp, string text);

        Task<string> BindingMessage(string uuid, string agreement, string signing);

        Task<string> DirectChannel(string a, string b);

        Task<string> PartyChannel(string partyId);

        Task<string> Clean(string text);

        Task<ChatDeviceKeys> CreateKeys();

        Task<ChatDeviceKeys> ImportKeys(string agreementPkcs8, string signingPkcs8);

        Task<(string Agreement, string Signing)> ExportKeys(ChatDeviceKeys keys);

        Task<ChatEnvelope> Seal(string channel, string sender, string text, long timestamp, ChatDeviceKeys me, IReadOnlyDictionary<string, byte[]> recipients);

        Task<ChatPayload?> Open(ChatEnvelope envelope, string channel, ChatDeviceKeys me);

        Task<bool> Verify(ChatPayload payload, string channel, string sender, byte[] signingSpki);

        Task<bool> IsAuthentic(string uuid, DeviceKey key);
    }
}
