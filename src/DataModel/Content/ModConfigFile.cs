namespace AxoClient.DataModel.Content
{
    public sealed record ModConfigFile(string Path, string Format, long Size, DateTimeOffset Modified, string? ModName, string? IconUrl);
}
