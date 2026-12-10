namespace AxoClient.App.Bridge.Requests
{
    public sealed record ModConfigFileData(string Id, string Path);

    public sealed record ModConfigSaveData(string Id, string Path, string Text, string Version);

    public sealed record ModConfigRestoreData(string Id, string Path, string Backup);

    public sealed record ModConfigSearchData(string Id, string Query);
}
