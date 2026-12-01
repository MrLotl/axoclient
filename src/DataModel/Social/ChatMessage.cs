namespace AxoClient.DataModel.Social
{
    /// <summary>Eine Nachricht an einen Freund oder in der Gruppe, <c>Created</c> in Unix-Millisekunden.</summary>
    public sealed record ChatMessage(long Id, string Sender, string Name, string Text, long Created);
}
