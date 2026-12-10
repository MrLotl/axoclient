namespace AxoClient.DataModel.Content
{
    public sealed record ModBundleResult(IReadOnlyList<string> Installed, IReadOnlyList<string> Failed);
}
