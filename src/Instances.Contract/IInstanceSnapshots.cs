using AxoClient.Common;
using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IInstanceSnapshots
    {
        Task<IReadOnlyList<SnapshotInfo>> List(string instanceId, CancellationToken cancellationToken = default);

        // reason gesetzt: automatischer Stand (z. B. "updates"), davon bleiben nur die neuesten erhalten.
        Task<SnapshotInfo> Create(string instanceId, string? label, string? reason, JobContext job);

        Task Restore(string instanceId, string file, JobContext job);

        Task Delete(string instanceId, string file, CancellationToken cancellationToken = default);
    }
}
