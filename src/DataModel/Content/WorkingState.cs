using AxoClient.Common;

namespace AxoClient.DataModel.Content
{
    public sealed class WorkingState : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public DateTimeOffset SavedAt { get; set; }
        public List<ContentEntry> Mods { get; set; } = [];
        public bool HasConfig { get; set; }
    }
}
