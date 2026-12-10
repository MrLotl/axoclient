namespace AxoClient.DataModel.Content
{
    public sealed class ModMetadata
    {
        public string? ModId { get; set; }
        public List<string> Loaders { get; set; } = [];

        public string? MinecraftRange { get; set; }
        public string? LoaderRange { get; set; }

        public List<string> Depends { get; set; } = [];
        public List<string> Breaks { get; set; } = [];
        public List<string> Conflicts { get; set; } = [];

        public Dictionary<string, string> BreakRanges { get; set; } = [];
        public Dictionary<string, string> ConflictRanges { get; set; } = [];

        public string? ModVersion { get; set; }

        public int Format { get; set; }

        public const int CurrentFormat = 7;

        public List<string> Provides { get; set; } = [];

        public List<string> Packages { get; set; } = [];

        public List<string> Mixins { get; set; } = [];

        public Dictionary<string, List<string>> Libraries { get; set; } = [];
    }
}
