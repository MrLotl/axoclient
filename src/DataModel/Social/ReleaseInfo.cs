namespace AxoClient.DataModel.Social
{
    public sealed record ReleaseInfo(long Id, string Version, bool Beta, long Created, string Url);
}
