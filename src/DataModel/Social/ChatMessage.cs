namespace AxoClient.DataModel.Social
{
    public sealed record ChatMessage(long Id, string Sender, string Name, string Text, long Created, ChatSecurity Security = ChatSecurity.Encrypted);
}
