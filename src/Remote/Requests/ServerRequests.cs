using AxoClient.DataModel.Content;
using AxoClient.DataModel.Servers;

namespace AxoClient.Remote.Requests
{
    public sealed record SoftwareData(ServerSoftware Software);

    public sealed record ServerSaveData(string? Id, string Name, ServerSoftware Software, string Version, int Port, int MaxPlayers, int MemoryMb,
            bool OpenToInternet, bool EulaAccepted, string? ImportRef = null, string? Folder = null);

    public sealed record ServerImageData(string Id, bool Banner, string? Base64);

    public sealed record ServerPlayerActionData(string Id, string Action, string? Name);


    public sealed record ServerFileSaveData(string Id, string Text, string Version);

    public sealed record ServerFileRestoreData(string Id, string Backup);

    public sealed record ServerAddonSearchData(string Id, string Text, SearchSort Sort = SearchSort.Popular, List<string>? Categories = null, int Page = 0,
        int PageSize = 20);

    public sealed record ServerAddonData(string Id, string ProjectId, string? VersionId = null);

    public sealed record ServerAddonUpdatesData(string Id, List<ServerAddonUpdate> Updates);

    public sealed record IdData(string Id);

    public sealed record BackdropData(string Id, bool GradientOnly, int PanoramaView);

    public sealed record CrashActionData(string Id, string Action, string? File);

    public sealed record ConsoleData(string Key, int Max = 5000);

    public sealed record CommandData(string Id, string Command);

    public sealed record ServerImageRequest(string Id, bool Banner);

    public sealed record PairData(string Name);

    public sealed record ServerWhitelistData(string Id, List<string> Names);

    public sealed record HostFolderData(string? Path = null);

    public sealed record HostNewFolderData(string Path, string Name);

    public sealed record HostPairData(string Code);

    public sealed record HostUpdateData(string Id, string Name, string? Address);

    public sealed record HostAutostartData(bool Enabled);

    public sealed record TunnelSetData(string Id, bool Enabled);

    public sealed record ServerNameData(string Id, string Name);

    public sealed record ServerInviteData(string Id, string Address, List<string> Recipients, bool Whitelist);

    public sealed record ServerAddonFileData(string Id, string File, bool Enabled = true);
}
