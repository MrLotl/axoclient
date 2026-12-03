namespace AxoClient.DataModel.Diagnostics
{
    /// <summary>Instanz, die lange nicht gespielt wurde, mit ihrem Platzbedarf (Aufräum-Vorschlag).</summary>
    public sealed record InactiveInstance(string Id, string Name, long Size, DateTimeOffset? LastPlayed, DateTimeOffset CreatedAt);
}
