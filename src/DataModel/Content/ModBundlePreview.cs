namespace AxoClient.DataModel.Content
{
    public sealed record ModBundlePreview(
        string Bundle,
        bool Supported,
        bool Locked,
        string MinecraftVersion,
        string Loader,
        IReadOnlyList<BundleModOption> Mods);
}
