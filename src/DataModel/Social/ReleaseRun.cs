namespace AxoClient.DataModel.Social
{
    public sealed record ReleaseRun(long Id, string Title, string Status, string? Conclusion, long Created, string Url);
}
