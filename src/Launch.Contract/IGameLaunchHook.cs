using AxoClient.Common;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Contract
{
    public interface IGameLaunchHook
    {
        Task BeforeStart(LaunchContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        Task<IEnumerable<string>> JvmArguments(LaunchContext context) => Task.FromResult<IEnumerable<string>>([]);

        Task OnStarted(LaunchContext context, RunningProcess process)
        {
            return Task.CompletedTask;
        }

        Task OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
            return Task.CompletedTask;
        }
    }
}
