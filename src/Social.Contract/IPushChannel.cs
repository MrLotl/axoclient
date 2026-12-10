using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IPushChannel
    {
        bool Connected { get; }

        event Action? ConnectionChanged;

        event Action? SyncRequested;

        event Action<PresenceUpdate>? PresenceChanged;

        event Action<EncryptedChatEvent>? ChatReceived;

        Task Start();

        Task Stop();
    }
}
