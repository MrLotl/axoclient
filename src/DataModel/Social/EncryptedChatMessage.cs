using System.Text.Json;

namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Eine Nachricht, wie der Dienst sie liefert: <c>Envelope</c> ist verschlüsselt (nur Geräte mit passendem Schlüssel
    /// können sie lesen), <c>Text</c> gibt es nur bei älteren Nachrichten von vor der Verschlüsselung.
    /// </summary>
    public sealed record EncryptedChatMessage(long Id, string Sender, string Name, long Created, JsonElement? Envelope, string? Text);
}
