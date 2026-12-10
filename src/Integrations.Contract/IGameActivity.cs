using AxoClient.Launch.Contract;

namespace AxoClient.Integrations.Contract
{
    public interface IGameActivity : IGameLaunchHook
    {
        string? JoinAddress { get; }

        string? InstanceName { get; }

        string? Minecraft { get; }

        DateTimeOffset? StartedAt { get; }

        event Action<string?>? JoinAddressChanged;

        event Action? Changed;
    }
}
