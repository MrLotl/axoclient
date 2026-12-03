using AxoClient.Common;
using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    /// <summary>Leistungspaket: bewährte Performance-Mods mit einem Klick installieren.</summary>
    public interface IPerformanceMods
    {
        IReadOnlyList<PerformanceModDefinition> Catalog { get; }

        /// <summary>Welche Paket-Mods für diese Instanz passen, schon da sind oder sich mit etwas beißen.</summary>
        Task<PerformanceModsPreview> Preview(string instanceId, CancellationToken cancellationToken = default);

        /// <summary>Installiert die gewählten Mods (Schlüssel) samt Abhängigkeiten. Unpassende werden übersprungen.</summary>
        Task<PerformanceModsResult> Install(string instanceId, IReadOnlyCollection<string> keys, JobContext job);
    }
}
