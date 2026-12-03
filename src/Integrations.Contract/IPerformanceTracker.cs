using AxoClient.DataModel.Stats;
using AxoClient.Launch.Contract;

namespace AxoClient.Integrations.Contract
{
    /// <summary>Misst über die AxoMod die Bildrate je Spielsitzung und meldet, wenn sie nach einer Mod-Änderung einbricht.</summary>
    public interface IPerformanceTracker : IGameLaunchHook
    {
        Task<PerformanceLog> Load(string instanceId, CancellationToken cancellationToken = default);
    }
}
