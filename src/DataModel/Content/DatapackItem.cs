namespace AxoClient.DataModel.Content
{
    public sealed record DatapackItem(
        string File,
        string Name,
        string? Version,
        bool Enabled,
        bool IsFolder,
        ContentSource Source,
        string? ProjectId,
        string? IconUrl,
        string? Author,
        long Size);
}
