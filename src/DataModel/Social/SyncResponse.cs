namespace AxoClient.DataModel.Social
{
    /// <summary>Antwort von <c>POST /v2/sync</c>: alles in einem Aufruf.</summary>
    public sealed record SyncResponse(
        Me Me,
        List<Friend> Friends,
        List<ServiceNotification> Notifications,
        List<InboxItem> Inbox,
        Party? Party = null,
        UnreadChats? Unread = null,
        List<SharedPack>? Packs = null);
}
