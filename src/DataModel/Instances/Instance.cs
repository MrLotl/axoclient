using AxoClient.Common;
using AxoClient.DataModel.Game;

namespace AxoClient.DataModel.Instances
{
    public sealed class Instance : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public MinecraftVersionRef Minecraft { get; set; } = new("1.21.4", VersionType.Release);
        public LoaderRef Loader { get; set; } = new(LoaderType.Vanilla, null);

        public int? MemoryMb { get; set; }

        public string JavaArgs { get; set; } = "";
        public InstanceImages Images { get; set; } = new();
        public InstanceOrigin Origin { get; set; } = new();
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        public bool AxoMod { get; set; } = true;

        public ModLock ModLock { get; set; } = new();

        public bool SyncSettings { get; set; } = true;

        public SharedInstanceLink? Shared { get; set; }

        public string? PerformanceProfile { get; set; }
    }
}
