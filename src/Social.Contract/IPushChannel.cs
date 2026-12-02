using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>Push-Verbindung zum Dienst, solange der Launcher läuft.</summary>
    public interface IPushChannel
    {
        /// <summary>Verbunden: der Launcher muss dann nur noch selten nachfragen.</summary>
        bool Connected { get; }

        /// <summary>Verbindung auf- oder abgebaut.</summary>
        event Action? ConnectionChanged;

        /// <summary>Es gibt Neues, bitte abgleichen.</summary>
        event Action? SyncRequested;

        event Action<PresenceUpdate>? PresenceChanged;

        event Action<EncryptedChatEvent>? ChatReceived;

        void Start();

        void Stop();
    }
}
