namespace AxoClient.DataModel.Social
{
    public sealed record OpenedContent(string? Text, ChatSecurity Security, ChatPayload? Payload);
}
