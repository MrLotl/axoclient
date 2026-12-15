namespace AxoClient.DataModel.Servers
{
    public sealed record ServerPlayerEntry(string Name, string? Uuid, string? Reason = null, string? Created = null);

    public sealed record ServerPlayers(
        bool WhitelistOn,
        bool OnlineMode,
        IReadOnlyList<ServerPlayerEntry> Whitelist,
        IReadOnlyList<ServerPlayerEntry> Ops,
        IReadOnlyList<ServerPlayerEntry> Banned);

    public sealed record ServerAddon(
        string File,
        string Name,
        bool Enabled,
        long Size,
        string? ProjectId,
        string? Version,
        string? IconUrl);

    public sealed record ServerAddonHit(
        string Id,
        string Slug,
        string Title,
        string Author,
        string Description,
        string? IconUrl,
        long Downloads,
        bool Installed);

    public sealed record ServerAddonPage(IReadOnlyList<ServerAddonHit> Items, int Total);
}
