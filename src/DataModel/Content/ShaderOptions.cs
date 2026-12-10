namespace AxoClient.DataModel.Content
{
    public sealed record ShaderPackInfo(string File, bool Active);

    public sealed record ShaderOption(
        string Name,
        bool Toggle,
        string Default,
        IReadOnlyList<string> Values,
        string Label,
        string? Comment,
        bool Slider,
        IReadOnlyDictionary<string, string> ValueLabels,
        string? Prefix,
        string? Suffix);

    public sealed record ShaderScreen(string Id, string Label, string? Comment, IReadOnlyList<string> Items);

    public sealed record ShaderProfile(string Id, string Label, IReadOnlyDictionary<string, string> Values);

    public sealed record ShaderOptionsDocument(
        string File,
        IReadOnlyList<ShaderOption> Options,
        IReadOnlyList<ShaderScreen> Screens,
        IReadOnlyList<ShaderProfile> Profiles,
        string? ProfileComment,
        IReadOnlyDictionary<string, string> Values,
        string Version);
}
