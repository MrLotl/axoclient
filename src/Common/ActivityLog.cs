namespace AxoClient.Common
{
    public sealed class ActivityLog : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public long TotalSeconds { get; set; }

        public string? FirstPlayed { get; set; }
        public string? FirstStarted { get; set; }
        public DateTimeOffset? LastPlayed { get; set; }
        public DateTimeOffset? LastStarted { get; set; }
        public long LastSessionSeconds { get; set; }
        public SortedDictionary<string, long> Days { get; set; } = new();
    }
}
