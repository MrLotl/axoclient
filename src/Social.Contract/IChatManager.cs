using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IChatManager
    {
        UnreadChats Unread { get; }

        /// <summary>Verlauf mit einem Freund, oder der Gruppe, wenn <paramref name="friend"/> fehlt.</summary>
        Task<ChatPage> Load(string? friend, long? before, CancellationToken cancellationToken);

        Task<ChatMessage> Send(string? friend, string text, CancellationToken cancellationToken);

        Task MarkRead(string? friend, CancellationToken cancellationToken);

        /// <summary>
        /// Belege für eine Meldung: die letzten Nachrichten mit einem Freund, entschlüsselt und mit Unterschrift des Absenders.
        /// Der Dienst nimmt nur auf, was er gegen die hinterlegten Schlüssel prüfen kann.
        /// </summary>
        Task<IReadOnlyList<object>> Evidence(string friend, CancellationToken cancellationToken);
    }
}
