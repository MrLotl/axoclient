using AxoClient.Common;
using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    /// <summary>
    /// Mod-Bündel für die Mods-Seite: <c>performance</c> (Leistungs-Mods) und <c>recommended</c> (empfohlene Client-Mods).
    /// Mit einem Klick installieren, vorher je Instanz geprüft.
    /// </summary>
    public interface IModBundles
    {
        /// <summary>Die Mods eines Bündels. Unbekanntes Bündel: <c>errors.invalidInput</c>.</summary>
        IReadOnlyList<BundleModDefinition> Catalog(string bundle);

        /// <summary>Welche Mods des Bündels für diese Instanz passen, schon da sind oder sich mit etwas beißen.</summary>
        Task<ModBundlePreview> Preview(string instanceId, string bundle, CancellationToken cancellationToken = default);

        /// <summary>Installiert die gewählten Mods (Schlüssel) samt Abhängigkeiten. Unpassende werden übersprungen.</summary>
        Task<ModBundleResult> Install(string instanceId, string bundle, IReadOnlyCollection<string> keys, JobContext job);
    }
}
