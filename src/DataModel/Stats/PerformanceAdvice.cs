namespace AxoClient.DataModel.Stats
{
    public sealed record PerformanceAdvice(
        string Recommended,
        string? Current,
        long TotalMemoryMb,
        bool DedicatedGraphics,
        string? GraphicsName,

        bool SharedVideo,
        IReadOnlyList<PerformanceProfile> Profiles);
}
