using AxoClient.Common;

namespace AxoClient.DataModel.Content
{
    public sealed class DatapackDocument : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public Dictionary<string, List<ContentEntry>> Worlds { get; set; } = [];
    }
}
