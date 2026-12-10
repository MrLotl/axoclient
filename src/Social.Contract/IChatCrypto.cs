using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IChatCrypto
    {
        int MaxTextLength { get; }

        string KeyId(byte[] agreementSpki);

        string SignedText(string channel, string sender, long timestamp, string text);

        string BindingMessage(string uuid, string agreement, string signing);

        string DirectChannel(string a, string b);

        string PartyChannel(string partyId);

        string Clean(string text);

        ChatDeviceKeys CreateKeys();

        ChatDeviceKeys ImportKeys(string agreementPkcs8, string signingPkcs8);

        (string Agreement, string Signing) ExportKeys(ChatDeviceKeys keys);

        ChatEnvelope Seal(string channel, string sender, string text, long timestamp, ChatDeviceKeys me, IReadOnlyDictionary<string, byte[]> recipients);

        ChatPayload? Open(ChatEnvelope envelope, string channel, ChatDeviceKeys me);

        bool Verify(ChatPayload payload, string channel, string sender, byte[] signingSpki);

        bool IsAuthentic(string uuid, DeviceKey key);
    }
}
