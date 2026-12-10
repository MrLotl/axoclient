namespace AxoClient.Integrations.Contract
{
    public interface IIngameLink
    {
        void Start();

        Task InstallMissing(string instanceId, string address, IReadOnlyList<(string Source, string ProjectId, string? VersionId)> mods);

        bool IsRelay(string address);
    }
}
