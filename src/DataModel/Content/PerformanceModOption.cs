namespace AxoClient.DataModel.Content
{
    /// <summary>Eine Mod des Leistungspakets, wie sie für eine bestimmte Instanz aussieht.</summary>
    /// <param name="State"><c>available</c>, <c>installed</c>, <c>disabled</c> (liegt da, ist aber aus), <c>unavailable</c> oder <c>conflict</c>.</param>
    /// <param name="Conflict">Name der Mod, die im Weg ist (bei <c>conflict</c>).</param>
    /// <param name="File">Datei der vorhandenen Mod (bei <c>installed</c> und <c>disabled</c>).</param>
    public sealed record PerformanceModOption(
        string Key,
        string Name,
        string Group,
        string State,
        string? ProjectId,
        string? VersionId,
        string? IconUrl,
        string? Conflict,
        string? File);
}
