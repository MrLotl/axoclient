namespace AxoClient.DataModel.Social
{
    public sealed record RecipePreviewItem(string Type, string Source, string ProjectId, string VersionId, string Name, string? IconUrl,
        string? WebUrl, bool Pack, bool Known);
}
