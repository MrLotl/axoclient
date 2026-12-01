namespace AxoClient.DataModel.Social
{
    /// <summary>Aktuelle Fassung einer geteilten Instanz samt Rezept (JSON-Text).</summary>
    public sealed record SharedPackContent(string Id, InboxSender Owner, string Name, int Revision, string? Note, string Payload, long Updated);
}
