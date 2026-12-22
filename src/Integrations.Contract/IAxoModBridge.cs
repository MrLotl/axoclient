using System.Text.Json;
using AxoClient.Launch.Contract;

namespace AxoClient.Integrations.Contract
{
    public interface IAxoModBridge : IGameLaunchHook, IAsyncDisposable
    {
        bool PrivateOverlay { get; set; }

        event Action<string, string, JsonElement>? MessageReceived;

        int Port { get; }

        void Start();

        Task Send(string? instanceId, string type, object? data);

        IReadOnlyList<string> ConnectedInstances { get; }

        bool IsConnected(string instanceId);

        bool CanJoin(string instanceId);
    }
}
