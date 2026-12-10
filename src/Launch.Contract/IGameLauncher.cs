using AxoClient.Common;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Contract
{
    public interface IGameLauncher
    {
        event Action<RunningGame>? GameStarted;

        event Action<string>? GameExited;

        IReadOnlyList<RunningGame> Running { get; }

        bool AnyRunning { get; }

        Task<bool> IsRunning(string instanceId);

        Task Launch(string instanceId, QuickPlay? quickPlay = null);

        Task Stop(string instanceId);

        Task<IReadOnlyList<LogLine>> LogOf(string instanceId, int max = 5000);
    }
}
