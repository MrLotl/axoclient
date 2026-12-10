using AxoClient.Common;

namespace AxoClient.DataModel.Content
{
    public sealed class ContentDocument : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public List<ContentEntry> Mods { get; set; } = [];
        public List<ContentEntry> Resourcepacks { get; set; } = [];
        public List<ContentEntry> Shaderpacks { get; set; } = [];
        public List<string> IgnoredWarnings { get; set; } = [];

        public DateTimeOffset? ChangedAt { get; set; }
        public DateTimeOffset? CheckedAt { get; set; }

        public Task<List<ContentEntry>> ListOf(ContentType type) => Task.FromResult(type switch
        {
            ContentType.Mod => Mods,
            ContentType.ResourcePack => Resourcepacks,
            _ => Shaderpacks
        });
    }
}
