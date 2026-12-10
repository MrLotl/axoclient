using AxoClient.DataModel.Settings;
using AxoClient.Launch.Contract;

namespace AxoClient.Instances.Contract
{
    public interface ISettingsSync : IGameLaunchHook
    {
        bool HasProfile { get; }

        Task Seed(string instanceId, SyncSettings settings, CancellationToken cancellationToken);
    }
}
