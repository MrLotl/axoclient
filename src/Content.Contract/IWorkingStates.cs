using AxoClient.Common;
using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    public interface IWorkingStates
    {
        Task Save(string instanceId, CancellationToken cancellationToken = default);

        Task<WorkingStateInfo?> Info(string instanceId, CancellationToken cancellationToken = default);

        Task Restore(string instanceId, JobContext job);

        Task Undo(string instanceId, JobContext job);
    }
}
