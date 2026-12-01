using AxoClient.Common;
using AxoClient.DataModel.Updates;

namespace AxoClient.Updates.Contract
{
    public interface IUpdateService
    {
        UpdateView? Available { get; }

        bool IsInstalled { get; }

        void StartBackgroundChecks();

        Task<UpdateView?> Check(CancellationToken cancellationToken = default);

        Task Download(IProgress<double>? progress, CancellationToken cancellationToken);

        /// <summary>Installieren und neu starten. Läuft etwas, wird nicht installiert.</summary>
        Task ApplyAndRestart(JobContext job);

        /// <summary>Version vor dem letzten Update, zu der man zurückkehren kann, oder <c>null</c>.</summary>
        string? PreviousVersion { get; }

        /// <summary>Zur vorigen Version zurückkehren und neu starten. Die jetzige wird nicht noch einmal automatisch installiert.</summary>
        Task RollBack();

        /// <summary>Beim Beenden: heruntergeladenes Update einsetzen, der nächste Start ist dann die neue Version (Automatik).</summary>
        void ApplyOnExitIfReady();
    }
}
