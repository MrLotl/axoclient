namespace AxoClient.DataModel.Content
{
    /// <summary>Was beim Installieren des Leistungspakets geklappt hat und was nicht (Namen).</summary>
    public sealed record PerformanceModsResult(IReadOnlyList<string> Installed, IReadOnlyList<string> Failed);
}
