namespace AxoClient.DataModel.Content
{
    public sealed record ContentItem(
        string File,
        string Name,
        string? Version,
        bool Enabled,
        ContentSource Source,
        string? ProjectId,
        string? VersionId,
        string? IconUrl,
        string? Author,
        long Size,
        DateTimeOffset AddedAt,
        bool Locked,
        bool ModLocked,
        string? PreviousVersion = null);
}
