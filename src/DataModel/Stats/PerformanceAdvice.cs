namespace AxoClient.DataModel.Stats
{
    /// <summary>Leistungsprofile einer Instanz mit Empfehlung für diesen PC.</summary>
    public sealed record PerformanceAdvice(
        string Recommended,
        string? Current,
        long TotalMemoryMb,
        bool DedicatedGraphics,
        string? GraphicsName,

        /// <summary>Grafik kommt aus den geteilten Einstellungen: ein Profil ändert dann nur RAM und Java.</summary>
        bool SharedVideo,
        IReadOnlyList<PerformanceProfile> Profiles);
}
