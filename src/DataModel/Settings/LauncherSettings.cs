using AxoClient.Common;

namespace AxoClient.DataModel.Settings
{
    public sealed class LauncherSettings : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public bool Autostart { get; set; }

        public bool RunInBackground { get; set; } = true;
        public AfterLaunch AfterLaunch { get; set; } = AfterLaunch.Minimize;
        public GameSettings Game { get; set; } = new();
        public DefaultSettings Defaults { get; set; } = new();
        public IntegrationSettings Integrations { get; set; } = new();
        public SocialSettings Social { get; set; } = new();
        public AppearanceSettings Appearance { get; set; } = new();
        public NotificationSettings Notifications { get; set; } = new();
        public UpdateSettings Updates { get; set; } = new();
        public SyncSettings Sync { get; set; } = new();

        public bool SetupDone { get; set; }
    }
}
