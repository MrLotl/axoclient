using AxoClient.DataModel.Settings;

namespace AxoClient.Instances.Contract
{
    /// <summary>Abgleich zwischen gemeinsamem Profil und einer Instanz, ohne Dateizugriff (siehe <see cref="ISettingsSync"/>).</summary>
    public interface ISyncMerge
    {
        /// <summary>Bereich eines Schlüssels aus options.txt (<c>keybinds</c>, <c>video</c> …) oder null, wenn er nicht geteilt wird.</summary>
        string? CategoryOf(string key);

        /// <summary>Nur die Schlüssel der eingeschalteten Bereiche.</summary>
        bool IsShared(string key, SyncSettings settings);

        /// <summary>options.txt als geordnete Liste von Schlüssel und Wert (Reihenfolge bleibt, Zeilen ohne Doppelpunkt fallen weg).</summary>
        List<KeyValuePair<string, string>> ParseOptions(string text);

        /// <summary>
        /// Profil in die options.txt einer Instanz übernehmen: vorhandene Zeilen behalten ihren Platz, fehlende kommen ans Ende.
        /// Gibt es noch keine Datei, entsteht eine mit der Datenversion des Profils, damit Minecraft sie richtig liest.
        /// </summary>
        string ApplyOptions(string? instanceText, IReadOnlyDictionary<string, string> profile, string? profileVersion, SyncSettings settings);

        /// <summary>
        /// Was im Spiel geändert wurde, ins Profil übernehmen: Werte, die sich gegenüber dem Stand beim Start geändert haben,
        /// und neue Schlüssel (z. B. Tasten einer neuen Mod), die das Profil noch nicht kennt. Gibt zurück, ob sich etwas geändert hat.
        /// </summary>
        bool CaptureOptions(IReadOnlyDictionary<string, string> instance, IReadOnlyDictionary<string, string>? atStart,
            Dictionary<string, string> profile, SyncSettings settings);

        /// <summary>Serverliste für den Start: erst das Profil, dann was nur diese Instanz kennt.</summary>
        List<(string Name, string Address)> ApplyServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)> instance);

        /// <summary>
        /// Änderungen aus dem Spiel ins Profil: neue Server hinzu, entfernte heraus, umbenannte umbenannt (Abgleich mit dem Stand
        /// beim Start). Ohne Stand beim Start (erstes Mal) wird die Liste der Instanz zum Profil.
        /// </summary>
        List<(string Name, string Address)> CaptureServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)>? atStart, IReadOnlyList<(string Name, string Address)> instance);
    }
}
