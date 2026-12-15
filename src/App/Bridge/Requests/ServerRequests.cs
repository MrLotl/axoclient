using AxoClient.DataModel.Servers;

namespace AxoClient.App.Bridge.Requests
{
    public sealed record SoftwareData(ServerSoftware Software);

    public sealed record ServerSaveData(string? Id, string Name, ServerSoftware Software, string Version, int Port, int MaxPlayers, int MemoryMb,
            bool OpenToInternet, bool EulaAccepted, string? ImportRef = null);

    public sealed record ServerImageData(string Id, bool Banner, string? Base64);

    public sealed record ServerPlayerActionData(string Id, string Action, string? Name);

    public sealed record ServerPropertiesData(string Id, Dictionary<string, string> Values);

    public sealed record ServerAddonSearchData(string Id, string Text, int Page = 0);

    public sealed record ServerAddonData(string Id, string ProjectId);

    public sealed record ServerAddonFileData(string Id, string File, bool Enabled = true);
}
