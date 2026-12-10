namespace AxoClient.DataModel.Social
{
    public sealed record InboxContent(string Id, string Kind, string Title, InboxSender Sender, long Created, long Expires, string Payload,
        ChatSecurity Security);
}
