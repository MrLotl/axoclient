using AxoClient.DataModel.Stats;

namespace AxoClient.Instances.Contract
{
    public interface IPerformanceProfiles
    {
        Task<PerformanceAdvice> Advice(string instanceId, CancellationToken cancellationToken = default);

        Task<PerformanceAdvice> Apply(string instanceId, string profileId, CancellationToken cancellationToken = default);
    }
}
