namespace AxoClient.DataModel.Stats
{
    /// <summary>Was ein Leistungsprofil für eine bestimmte Instanz auf diesem PC einstellt.</summary>
    public sealed record PerformanceProfile(
        string Id,
        int MemoryMb,
        int RenderDistance,
        int SimulationDistance,

        /// <summary>260 = unbegrenzt (wie in Minecraft).</summary>
        int MaxFps,

        /// <summary>0 schnell, 1 schön.</summary>
        int GraphicsMode,

        /// <summary>0 alle, 1 weniger, 2 minimal.</summary>
        int Particles,
        bool EntityShadows,

        /// <summary>Setzt angepasste Speicherbereinigung (G1) als Java-Argumente.</summary>
        bool TunedJava);
}
