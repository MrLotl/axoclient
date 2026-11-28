namespace AxoClient.DataModel.Settings
{
    public sealed class NotificationSettings
    {
        public bool WindowsToasts { get; set; } = true;
        public bool QuietWhilePlaying { get; set; } = true;
        public bool InvitesWhilePlaying { get; set; } = true;
        public FriendOnServerScope FriendOnServerScope { get; set; } = FriendOnServerScope.Active;
        /// <summary>Welche Arten in der Glocke erscheinen.</summary>
        public NotificationTypes Types { get; set; } = new();

        /// <summary>Welche Arten zusätzlich als Windows-Benachrichtigung erscheinen (nur wenn <see cref="WindowsToasts"/> an ist).</summary>
        public NotificationTypes ToastTypes { get; set; } = new();
    }
}
