namespace AxoClient.DataModel.Content
{
    /// <param name="Bundle"><c>performance</c> oder <c>recommended</c>.</param>
    /// <param name="Supported">Nein bei Vanilla-Instanzen (ohne Mod-Loader).</param>
    /// <param name="Locked">Mod-Schutz „Komplett“: es darf nichts dazukommen.</param>
    public sealed record ModBundlePreview(
        string Bundle,
        bool Supported,
        bool Locked,
        string MinecraftVersion,
        string Loader,
        IReadOnlyList<BundleModOption> Mods);
}
