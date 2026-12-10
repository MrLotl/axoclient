namespace AxoClient.DataModel.Settings
{
    public sealed class SyncSettings
    {
        public bool Enabled { get; set; }
        public bool Keybinds { get; set; } = true;
        public bool Video { get; set; } = true;
        public bool Sound { get; set; } = true;
        public bool Controls { get; set; } = true;

        public bool Interface { get; set; } = true;

        public bool Servers { get; set; } = true;

        public bool ResourcePacks { get; set; }
    }
}
