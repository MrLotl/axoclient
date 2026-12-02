namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Ein Paket aus dem Postfach, entschlüsselt. <c>Payload</c> ist das Rezept bzw. der Inhalt als JSON-Text.
    /// <c>Security</c>: verschlüsselt und vom Absender unterschrieben, oder eine ältere bzw. eine Einladung (<c>Plain</c>).
    /// </summary>
    public sealed record InboxContent(string Id, string Kind, string Title, InboxSender Sender, long Created, long Expires, string Payload,
        ChatSecurity Security);
}
