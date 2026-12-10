using CmlLib.Core;
using AxoClient.Common;
using AxoClient.DataModel.Accounts;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Settings;

namespace AxoClient.DataModel.Launch
{
    public sealed class LaunchContext
    {
        public required string LaunchId { get; init; }
        public required Instance Instance { get; set; }
        public required ContentDocument Content { get; set; }
        public required LauncherSettings Settings { get; init; }
        public required MinecraftPath GamePath { get; init; }
        public required string GameDir { get; init; }
        public QuickPlay? QuickPlay { get; init; }

        public GameSession? Session { get; set; }

        public bool Offline { get; set; }

        public string? VersionName { get; set; }

        public bool NeedsInstall { get; set; }

        public string? JavaOverride { get; set; }

        public int MemoryMb => Instance.MemoryMb ?? Settings.Defaults.MemoryMb;

        public bool ContentChanged => Content.CheckedAt == null || Content.ChangedAt == null || Content.ChangedAt > Content.CheckedAt;

        public List<TextRef> Hints { get; } = [];

        public Dictionary<string, object> Bag { get; } = new();
    }
}
