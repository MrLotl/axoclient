using AxoClient.Common;

namespace AxoClient.DataModel.Stats
{
    /// <summary><c>instances/&lt;id&gt;/performance.json</c>: gemessene Bildrate der letzten Spielsitzungen.</summary>
    public sealed class PerformanceLog : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public List<PerformanceSession> Sessions { get; set; } = [];

        /// <summary>Aktive Mods und Shader je Fingerabdruck (nur die, auf die eine Sitzung verweist).</summary>
        public Dictionary<string, List<string>> ModSets { get; set; } = new();
    }
}
