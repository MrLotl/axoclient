using System.Text.Json.Serialization;

namespace AxoClient.DataModel.Content
{
    public sealed class ContentEntry
    {
        public string File { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Version { get; set; }
        public bool Enabled { get; set; } = true;
        public ContentSource Source { get; set; } = ContentSource.Local;
        public string? ProjectId { get; set; }
        public string? VersionId { get; set; }
        public ContentHashes Hashes { get; set; } = new(null, null);
        public long Size { get; set; }
        public List<string> Dependencies { get; set; } = [];

        public int MetaFormat { get; set; }
        public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset? Modified { get; set; }

        public ModMetadata? Meta { get; set; }

        public string? IconUrl { get; set; }
        public string? Author { get; set; }

        public ContentEntry? Previous { get; set; }

        [JsonIgnore]
        public string DiskName => Enabled ? File : File + ".disabled";
    }
}
