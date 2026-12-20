namespace AxoClient.DataModel.Content
{
    public sealed record ConfigFileInfo(string Path, string Format, long Size, DateTimeOffset Modified);
}
