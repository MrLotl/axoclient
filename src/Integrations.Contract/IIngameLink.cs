namespace AxoClient.Integrations.Contract
{
    public interface IIngameLink
    {
        Task Start();

        Task InstallMissing(string instanceId, string address, IReadOnlyList<(string Source, string ProjectId, string? VersionId)> mods);

        Task<bool> IsRelay(string address);
    }
}
