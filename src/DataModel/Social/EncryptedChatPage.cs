namespace AxoClient.DataModel.Social
{
    /// <summary>Ein Ausschnitt eines Verlaufs, wie der Dienst ihn liefert (noch verschlüsselt).</summary>
    public sealed record EncryptedChatPage(List<EncryptedChatMessage> Messages, bool More);
}
