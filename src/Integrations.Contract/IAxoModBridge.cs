using System.Text.Json;
using AxoClient.Launch.Contract;

namespace AxoClient.Integrations.Contract
{
    public interface IAxoModBridge : IGameLaunchHook, IAsyncDisposable
    {
        bool PrivateOverlay { get; set; }

        event Action<string, string, JsonElement>? MessageReceived;

        int Port { get; }

        Task Start();

        Task Send(string? instanceId, string type, object? data);

        IReadOnlyList<string> ConnectedInstances { get; }

        Task<bool> IsConnected(string instanceId);

        Task<bool> CanJoin(string instanceId);
    }
}
