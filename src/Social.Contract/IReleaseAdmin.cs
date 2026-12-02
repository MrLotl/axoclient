using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>Launcher veröffentlichen per Knopfdruck (nur Besitzer, mit Zwei-Faktor); gebaut wird auf GitHub.</summary>
    public interface IReleaseAdmin
    {
        Task<ReleaseState> State(CancellationToken cancellationToken);

        /// <summary>Release-Workflow starten: prüft, baut Mod und Launcher, veröffentlicht als <c>stable</c> oder <c>beta</c>.</summary>
        Task Publish(string version, string channel, CancellationToken cancellationToken);

        /// <summary>Eine Beta zur stabilen Version machen (dieselbe Datei, kein Neubau).</summary>
        Task Promote(string version, CancellationToken cancellationToken);
    }
}
