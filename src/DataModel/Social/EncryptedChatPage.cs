namespace AxoClient.DataModel.Social
{
    public sealed record EncryptedChatPage(List<EncryptedChatMessage> Messages, bool More);
}
