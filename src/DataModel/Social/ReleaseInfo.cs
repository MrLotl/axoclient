namespace AxoClient.DataModel.Social
{
    /// <summary>Eine veröffentlichte Launcher-Version; <c>Created</c> in Unix-Millisekunden.</summary>
    public sealed record ReleaseInfo(long Id, string Version, bool Beta, long Created, string Url);
}
