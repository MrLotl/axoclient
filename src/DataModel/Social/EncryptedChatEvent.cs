namespace AxoClient.DataModel.Social
{
    /// <summary>Neue Nachricht über den Push-Kanal, noch verschlüsselt.</summary>
    public sealed record EncryptedChatEvent(string? Friend, string? Party, EncryptedChatMessage Message);
}
