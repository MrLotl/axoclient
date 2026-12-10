namespace AxoClient.DataModel.Stats
{
    public sealed record PerformanceProfile(
        string Id,
        int MemoryMb,
        int RenderDistance,
        int SimulationDistance,

        int MaxFps,

        int GraphicsMode,

        int Particles,
        bool EntityShadows,

        bool TunedJava);
}
