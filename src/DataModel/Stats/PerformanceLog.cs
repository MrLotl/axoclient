using AxoClient.Common;

namespace AxoClient.DataModel.Stats
{
    public sealed class PerformanceLog : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public List<PerformanceSession> Sessions { get; set; } = [];

        public Dictionary<string, List<string>> ModSets { get; set; } = new();
    }
}
