namespace AxoClient.DataModel.Content
{
    /// <param name="Supported">Nein bei Vanilla-Instanzen (ohne Mod-Loader).</param>
    /// <param name="Locked">Mod-Schutz „Komplett“: es darf nichts dazukommen.</param>
    public sealed record PerformanceModsPreview(
        bool Supported,
        bool Locked,
        string MinecraftVersion,
        string Loader,
        IReadOnlyList<PerformanceModOption> Mods);
}
