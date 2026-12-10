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

        Task Add(string type, TextRef text, Dictionary<string, object?>? data = null, string? dedupeKey = null);

        Task ApplyRemote(IEnumerable<ServiceNotification> remote);

        Task<IReadOnlyList<ServiceNotification>> TakeUnprocessed(string account, IReadOnlyCollection<ServiceNotification> remote);

        Task RemoveByPrefix(string prefix);

        Task ClearRemote();

        Task MarkAllRead();

        Task RemoveForInstance(string instanceId);

        Task Remove(string id);
    }
}
