using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Contract
{
    public interface ILaunchPipeline
    {
        Task<LaunchContext> Prepare(string instanceId, QuickPlay? quickPlay, JobContext job);

        Task<bool> IsRepairIssue(CheckResult result, ContentDocument content);

        Task<bool> CanIgnore(CheckResult result);

        Task Ignore(string instanceId, string checkId, int index, CancellationToken cancellationToken);

        Task<IReadOnlyList<CheckResult>> Diagnose(string instanceId, CancellationToken cancellationToken);

        Task RepairOne(string instanceId, string checkId, int index, string? actionId, JobContext job);

        Task<int> RepairAll(string instanceId, JobContext job);
    }
}
