using AxoClient.DataModel.Stats;

namespace AxoClient.Instances.Contract
{
    public interface IPlaytimeStats
    {
        /// <summary>Spielzeit aller Instanzen zusammengefasst: Tage, Serien, Wochentage, Orte und Jahresrückblick.</summary>
        Task<PlaytimeOverview> Overview(CancellationToken cancellationToken = default);
    }
}
