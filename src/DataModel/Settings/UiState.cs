using AxoClient.Common;

namespace AxoClient.DataModel.Settings
{
    public sealed class UiState : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public string? LastInstance { get; set; }
        public ViewState Views { get; set; } = new();
        public SortState Sort { get; set; } = new();
        public SourceState ContentSource { get; set; } = new();

        public List<string> InstanceOrder { get; set; } = [];

        public List<InstanceFolder> Folders { get; set; } = [];
    }
}
