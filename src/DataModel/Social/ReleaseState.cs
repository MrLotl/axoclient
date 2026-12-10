namespace AxoClient.DataModel.Social
{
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
