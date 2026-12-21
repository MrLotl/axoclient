namespace AxoClient.DataModel.Servers
{
    public sealed record ServerView(
        string Id,
        string Name,
        ServerSoftware Software,
        string Version,
        int Port,
        int MaxPlayers,
        int MemoryMb,
        bool EulaAccepted,
        bool Running,
        bool Stopping,
        bool Detached,
        int OnlinePlayers,
        IReadOnlyList<string> Players,
        long? MemoryUsedMb,
        DateTimeOffset? StartedAt,
        string IconUrl,
        string? BannerUrl,
        bool GradientOnly,
        int PanoramaView,
        int? ModCount,
        long TotalUptimeSeconds);
}
