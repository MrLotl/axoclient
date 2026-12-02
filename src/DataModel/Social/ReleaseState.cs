namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Stand der Launcher-Veröffentlichungen auf GitHub (nur für den Besitzer): letzte stabile Version und Beta, ob sich
    /// die Beta ohne Neubau übernehmen lässt, Vorschläge für die nächste Version und die letzten Läufe des Release-Workflows.
    /// </summary>
    public sealed record ReleaseState(
        bool Configured,
        string? Repo,
        string? Branch,
        ReleaseInfo? Stable = null,
        ReleaseInfo? Beta = null,
        ReleaseInfo? Promotable = null,
        ReleaseSuggestions? Next = null,
        List<ReleaseRun>? Runs = null);
}
