using AxoClient.DataModel.Stats;
using AxoClient.Launch.Contract;

namespace AxoClient.Integrations.Contract
{
    public interface IPerformanceTracker : IGameLaunchHook
    {
        Task<PerformanceLog> Load(string instanceId, CancellationToken cancellationToken = default);
    }
}
