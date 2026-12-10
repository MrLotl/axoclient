using AxoClient.DataModel.Social;
using AxoClient.Launch.Contract;

namespace AxoClient.Social.Contract
{
    public interface ISocialManager : IGameLaunchHook
    {
        event Func<ServiceNotification, Task>? RemoteNotification;

        event Action<SyncResponse>? Synced;

        event Action? Reset;

        bool Hidden { get; }

        Me? Me { get; }

        IReadOnlyList<Friend> Friends { get; }

        IReadOnlyList<InboxItem> Inbox { get; }

        IReadOnlyList<BlockedPlayer> Blocked { get; }

        bool Available { get; }

        Task Start();

        Task Stop();

        Task GoOffline(CancellationToken cancellationToken);

        Task SetHidden(bool hidden);

        Task<FriendProfile> Profile(string uuid, CancellationToken cancellationToken);

        Task SyncNow(CancellationToken cancellationToken = default);

        Task SetJoinAddress(string? address);

        Task SendRequest(string name, CancellationToken cancellationToken);

        Task Accept(string uuid, CancellationToken cancellationToken);

        Task Decline(string uuid, CancellationToken cancellationToken);

        Task Remove(string uuid, CancellationToken cancellationToken);

        Task Block(string uuid, bool block, CancellationToken cancellationToken);

        Task<IReadOnlyList<BlockedPlayer>> LoadBlocked(CancellationToken cancellationToken);

        Task MarkNotificationsRead(CancellationToken cancellationToken);

        Task DeleteAccount(CancellationToken cancellationToken);
    }
}
