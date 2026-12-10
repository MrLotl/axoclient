namespace AxoClient.DataModel.Stats
{
    public sealed record PerformanceDrop(int Percent, int BeforeFps, int AfterFps, IReadOnlyList<string> Added, IReadOnlyList<string> Removed);
}
