using AxoClient.Common;

namespace AxoClient.DataModel.Social
{
    /// <summary><c>notifications.json</c>: lokale Einträge der Glocke und bis wohin die vom Dienst schon verarbeitet sind.</summary>
    public sealed class NotificationDocument : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public List<NotificationItem> Local { get; set; } = [];

        /// <summary>Je Konto (UUID) die höchste schon verarbeitete Nummer einer Benachrichtigung vom Dienst.</summary>
        public Dictionary<string, long> Processed { get; set; } = [];
    }
}
