namespace AxoClient.DataModel.Stats
{
    /// <summary>Eine Spielsitzung mit gemessener Bildrate (nur Zeit in der Welt ohne offenes Menü zählt).</summary>
    public sealed class PerformanceSession
    {
        public DateTimeOffset StartedAt { get; set; }

        /// <summary>Gemessene Minuten in der Welt.</summary>
        public int Minutes { get; set; }
        public int AverageFps { get; set; }

        /// <summary>Untere 5 % der Sekundenwerte: wie stark es ruckelt.</summary>
        public int LowFps { get; set; }

        /// <summary>Fingerabdruck der aktiven Mods und Shader, Schlüssel in <see cref="PerformanceLog.ModSets"/>.</summary>
        public string ModSet { get; set; } = "";
        public int ModCount { get; set; }
        public int MemoryMb { get; set; }
        public string? Profile { get; set; }
    }
}
