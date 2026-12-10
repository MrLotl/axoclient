namespace AxoClient.DataModel.Social
{
    public sealed record ChatEvent(string? Friend, string? Party, ChatMessage Message);
}
