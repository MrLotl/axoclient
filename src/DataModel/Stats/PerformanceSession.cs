namespace AxoClient.DataModel.Stats
{
    public sealed class PerformanceSession
    {
        public DateTimeOffset StartedAt { get; set; }

        public int Minutes { get; set; }
        public int AverageFps { get; set; }

        public int LowFps { get; set; }

        public string ModSet { get; set; } = "";
        public int ModCount { get; set; }
        public int MemoryMb { get; set; }
        public string? Profile { get; set; }
    }
}
