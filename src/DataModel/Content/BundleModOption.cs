namespace AxoClient.DataModel.Content
{
    public sealed record BundleModOption(
        string Key,
        string Name,
        string Group,
        bool Preselected,
        string State,
        string? ProjectId,
        string? VersionId,
        string? IconUrl,
        string? Conflict,
        string? File,
        IReadOnlyList<string> Excludes);
}
