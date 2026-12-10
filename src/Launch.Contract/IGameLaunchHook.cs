using AxoClient.Common;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Contract
{
    public interface IGameLaunchHook
    {
        Task BeforeStart(LaunchContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        IEnumerable<string> JvmArguments(LaunchContext context) => [];

        void OnStarted(LaunchContext context, RunningProcess process)
        {
        }

        void OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
        }
    }
}
