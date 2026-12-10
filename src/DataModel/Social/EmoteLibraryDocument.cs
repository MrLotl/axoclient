using AxoClient.Common;

namespace AxoClient.DataModel.Social
{
    public sealed class EmoteLibraryDocument : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public List<EmoteItem> Emotes { get; set; } = [];

        public List<string?>? Slots { get; set; }
    }
}
