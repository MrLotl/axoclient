using AxoClient.Common;
using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface INotificationManager
    {
        /// <summary>Wird von der App gesetzt: Ist der Launcher minimiert/ausgeblendet? Läuft Minecraft?</summary>
        Func<bool> IsInBackground { get; set; }

        Func<bool> IsPlaying { get; set; }

        /// <summary>Windows-Benachrichtigung anzeigen (von der App gesetzt).</summary>
        Action<NotificationItem>? ShowToast { get; set; }

        /// <summary>Gespeicherte Einträge laden (einmal beim Start).</summary>
        Task Load(CancellationToken cancellationToken = default);

        IReadOnlyList<NotificationItem> All { get; }

        int UnreadCount { get; }

        /// <summary>Lokale Benachrichtigung hinzufügen (z. B. Mod-Updates, Launcher-Update).</summary>
        void Add(string type, TextRef text, Dictionary<string, object?>? data = null, string? dedupeKey = null);

        /// <summary>Neue Liste vom Service übernehmen; neue Einträge melden.</summary>
        void ApplyRemote(IEnumerable<ServiceNotification> remote);

        /// <summary>
        /// Welche dieser Benachrichtigungen noch nie verarbeitet wurden, die älteste zuerst; sie gelten danach als verarbeitet.
        /// </summary>
        IReadOnlyList<ServiceNotification> TakeUnprocessed(string account, IReadOnlyCollection<ServiceNotification> remote);

        /// <summary>Einträge mit diesem Anfang der ID entfernen (z. B. gelesene Nachrichten).</summary>
        void RemoveByPrefix(string prefix);

        /// <summary>Fremde Einträge beim Kontowechsel vergessen.</summary>
        void ClearRemote();

        void MarkAllRead();

        /// <summary>Lokale Benachrichtigungen zu einer gelöschten Instanz entfernen (z. B. Mod-Updates).</summary>
        void RemoveForInstance(string instanceId);

        void Remove(string id);
    }
}
