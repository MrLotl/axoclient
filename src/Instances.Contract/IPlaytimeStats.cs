using AxoClient.DataModel.Stats;

namespace AxoClient.Instances.Contract
{
    public interface IPlaytimeStats
    {
        Task<PlaytimeOverview> Overview(CancellationToken cancellationToken = default);
    }
}
