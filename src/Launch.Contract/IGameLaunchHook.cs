using AxoClient.Common;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Contract
{
    /// <summary>Erweiterungen rund um den Spielstart (AxoMod-Verbindung, Discord-Status, Online-Status …).</summary>
    public interface IGameLaunchHook
    {
        /// <summary>Kurz vor dem Start, nach allen Prüfungen: Dateien der Instanz vorbereiten. Fehler halten den Start nicht auf.</summary>
        Task BeforeStart(LaunchContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <summary>Zusätzliche JVM-Argumente für diesen Start.</summary>
        IEnumerable<string> JvmArguments(LaunchContext context) => [];

        void OnStarted(LaunchContext context, RunningProcess process)
        {
        }

        void OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
        }
    }
}
