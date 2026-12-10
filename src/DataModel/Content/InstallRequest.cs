namespace AxoClient.DataModel.Content
{
    public sealed record InstallRequest(string Source, string ProjectId, string? VersionId = null);
}
