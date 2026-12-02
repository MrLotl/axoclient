namespace AxoClient.DataModel.Social
{
    /// <summary>Entschlüsselter Inhalt; <c>Text</c> ist null, wenn er für dieses Gerät nicht lesbar ist.</summary>
    public sealed record OpenedContent(string? Text, ChatSecurity Security, ChatPayload? Payload);
}
