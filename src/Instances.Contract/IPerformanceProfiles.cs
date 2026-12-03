using AxoClient.DataModel.Stats;

namespace AxoClient.Instances.Contract
{
    public interface IPerformanceProfiles
    {
        /// <summary>Die drei Profile mit den Werten für diese Instanz und die Empfehlung für diesen PC.</summary>
        Task<PerformanceAdvice> Advice(string instanceId, CancellationToken cancellationToken = default);

        /// <summary>Profil anwenden: RAM, Java-Argumente und Grafik in <c>options.txt</c>. Nicht, solange die Instanz läuft.</summary>
        Task<PerformanceAdvice> Apply(string instanceId, string profileId, CancellationToken cancellationToken = default);
    }
}
