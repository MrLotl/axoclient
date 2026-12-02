namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Eine entschlüsselte Nachricht an einen Freund oder in der Gruppe, <c>Created</c> in Unix-Millisekunden.
    /// <c>Security</c>: <see cref="ChatSecurity"/>.
    /// </summary>
    public sealed record ChatMessage(long Id, string Sender, string Name, string Text, long Created, ChatSecurity Security = ChatSecurity.Encrypted);
}
