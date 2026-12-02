using System.Text.Json;

namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Aktuelle Fassung einer geteilten Instanz. Vom Dienst kommt das Rezept verschlüsselt (<c>Envelope</c>); nach dem
    /// Entschlüsseln steht es als JSON-Text in <c>Payload</c>.
    /// </summary>
    public sealed record SharedPackContent(string Id, InboxSender Owner, string Name, int Revision, string? Note, string? Payload,
        JsonElement? Envelope, long Updated);
}
