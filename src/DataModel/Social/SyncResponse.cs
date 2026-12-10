namespace AxoClient.DataModel.Social
{
    public sealed record SyncResponse(
        Me Me,
        List<Friend> Friends,
        List<ServiceNotification> Notifications,
        List<InboxItem> Inbox,
        Party? Party = null,
        UnreadChats? Unread = null,
        List<SharedPack>? Packs = null);
}
