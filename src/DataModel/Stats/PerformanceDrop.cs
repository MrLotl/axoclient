namespace AxoClient.DataModel.Stats
{
    /// <summary>Die Bildrate ist nach einer Änderung an Mods oder Shadern deutlich gesunken.</summary>
    public sealed record PerformanceDrop(int Percent, int BeforeFps, int AfterFps, IReadOnlyList<string> Added, IReadOnlyList<string> Removed);
}
