using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    /// <summary>
    /// Prüft Mod-Dateien auf Merkmale von Schadsoftware (Token- und Passwortdiebe, Nachladen fremden Codes, Autostart) und
    /// den PC auf bekannte Spuren von Fractureiser. Ersetzt keinen Virenscanner, findet aber die verbreiteten Muster.
    /// </summary>
    public interface IModScanner
    {
        /// <summary>Eine Datei prüfen (Jar samt eingebetteter Jars). Ergebnisse werden je Hash zwischengespeichert.</summary>
        Task<IReadOnlyList<ModScanFinding>> Scan(string path, string? sha1, CancellationToken cancellationToken);

        /// <summary>Bekannte Spuren von Fractureiser auf diesem PC (Pfade), leer wenn keine.</summary>
        IReadOnlyList<string> SystemIndicators();
    }
}
