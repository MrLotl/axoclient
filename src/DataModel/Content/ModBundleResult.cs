namespace AxoClient.DataModel.Content
{
    /// <summary>Was beim Installieren eines Mod-Bündels geklappt hat und was nicht (Namen).</summary>
    public sealed record ModBundleResult(IReadOnlyList<string> Installed, IReadOnlyList<string> Failed);
}
