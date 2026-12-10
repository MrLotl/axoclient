namespace AxoClient.DataModel.Servers
{
    public sealed record ServerImportInfo(string Name, ServerSoftware Software, string? Version, int Port, int MaxPlayers, bool EulaAccepted,
        int Worlds, int Plugins, int Mods);
}
