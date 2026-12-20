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

    public sealed record ServerAddonUpdate(
        string File,
        string Name,
        string OldVersion,
        string NewVersion,
        string ProjectId,
        string VersionId,
        string? IconUrl);

    // Messpunkt des Leistungsverlaufs. Tps gibt es nur, solange jemand spielt; LagMs ist der Rückstand, den der Server selbst gemeldet hat.
    public sealed record ServerSample(DateTimeOffset At, long MemoryMb, int Players, double? Tps, int? LagMs);
}
