namespace AxoClient.DataModel.Content
{
    public sealed record ConfigFile(string Path, string Format, string FullPath, string BackupDirectory);
}
