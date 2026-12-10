namespace AxoClient.DataModel.Social
{
    public sealed record EncryptedChatEvent(string? Friend, string? Party, EncryptedChatMessage Message);
}
