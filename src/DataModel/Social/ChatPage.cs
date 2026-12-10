namespace AxoClient.DataModel.Social
{
    public sealed record ChatPage(List<ChatMessage> Messages, bool More);
}
