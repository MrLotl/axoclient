using AxoClient.Common;
using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface INotificationManager
    {
        Func<bool> IsInBackground { get; set; }

        Func<bool> IsPlaying { get; set; }

        Action<NotificationItem>? ShowToast { get; set; }

        Task Load(CancellationToken cancellationToken = default);

        IReadOnlyList<NotificationItem> All { get; }

        int UnreadCount { get; }

        void Add(string type, TextRef text, Dictionary<string, object?>? data = null, string? dedupeKey = null);

        void ApplyRemote(IEnumerable<ServiceNotification> remote);

        IReadOnlyList<ServiceNotification> TakeUnprocessed(string account, IReadOnlyCollection<ServiceNotification> remote);

        void RemoveByPrefix(string prefix);

        void ClearRemote();

        void MarkAllRead();

        void RemoveForInstance(string instanceId);

        void Remove(string id);
    }
}
