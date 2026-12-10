using AxoClient.Common;
using AxoClient.DataModel.Updates;

namespace AxoClient.Updates.Contract
{
    public interface IUpdateManager
    {
        UpdateView? Available { get; }

        bool IsInstalled { get; }

        Task StartBackgroundChecks();

        Task<UpdateView?> Check(CancellationToken cancellationToken = default);

        Task Download(IProgress<double>? progress, CancellationToken cancellationToken);

        Task ApplyAndRestart(JobContext job);

        string? PreviousVersion { get; }

        Task RollBack();

        Task ApplyOnExitIfReady();
    }
}
