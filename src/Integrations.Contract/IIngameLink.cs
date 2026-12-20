using AxoClient.DataModel.Launch;

namespace AxoClient.Integrations.Contract
{
    public interface IIngameLink
    {
        Task Start();

        Task InstallMissing(string instanceId, string address, IReadOnlyList<(string Source, string ProjectId, string? VersionId)> mods);

        Task<RunningJoin?> JoinRunning(string address, string? name, string? instanceId);

        Task<bool> IsRelay(string address);
    }
}
