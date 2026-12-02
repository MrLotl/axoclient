using AxoClient.DataModel.Settings;
using AxoClient.Launch.Contract;

namespace AxoClient.Instances.Contract
{
    /// <summary>
    /// Einstellungen zwischen Instanzen teilen (Tasten, Grafik, Ton, Steuerung, Oberfläche, Serverliste, Ressourcenpakete).
    /// Als Start-Erweiterung: vor dem Start gemeinsames Profil übernehmen, nach dem Spielen Änderungen zurückschreiben.
    /// </summary>
    public interface ISettingsSync : IGameLaunchHook
    {
        /// <summary>Gibt es schon ein gemeinsames Profil?</summary>
        bool HasProfile { get; }

        /// <summary>Das Profil aus einer Instanz neu anlegen (überschreibt die gewählten Bereiche).</summary>
        Task Seed(string instanceId, SyncSettings settings, CancellationToken cancellationToken);
    }
}
