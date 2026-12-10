namespace AxoClient.DataModel.Content
{
    public sealed record BundleModDefinition(
        string Key,
        string Name,
        string Group,
        bool Preselected,
        IReadOnlyList<string> ProjectIds,
        IReadOnlyList<string> ModIds,
        IReadOnlyList<string> Conflicts,
        IReadOnlyList<string> Requires);
}
