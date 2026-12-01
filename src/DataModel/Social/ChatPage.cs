namespace AxoClient.DataModel.Social
{
    /// <summary>Ein Ausschnitt eines Verlaufs, älteste Nachricht zuerst; <c>More</c> = es gibt noch ältere.</summary>
    public sealed record ChatPage(List<ChatMessage> Messages, bool More);
}
