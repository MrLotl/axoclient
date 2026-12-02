namespace AxoClient.DataModel.Social
{
    /// <summary>Ein Lauf des Release-Workflows: <c>Status</c> queued/in_progress/completed, <c>Conclusion</c> success/failure …</summary>
    public sealed record ReleaseRun(long Id, string Title, string Status, string? Conclusion, long Created, string Url);
}
