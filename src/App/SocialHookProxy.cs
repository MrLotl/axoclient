using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.Launch.Contract;

namespace AxoClient.App
{
    public sealed class SocialHookProxy : IGameLaunchHook
    {
        public IGameLaunchHook? Target { get; set; }

        async Task IGameLaunchHook.OnStarted(LaunchContext context, RunningProcess process)
        {
            await (Target?.OnStarted(context, process)??Task.CompletedTask);
        }

        async Task IGameLaunchHook.OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
            await (Target?.OnExited(context, process, exitCode, crashed)??Task.CompletedTask);
        }
    }
}
