namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Ein Inhalt aus einem Rezept, mit Namen und Bild von Modrinth bzw. CurseForge. <c>Known</c> = false: das Projekt
    /// ließ sich dort nicht finden (gelöscht, falsche ID oder Quelle nicht erreichbar).
    /// </summary>
    public sealed record RecipePreviewItem(string Type, string Source, string ProjectId, string VersionId, string Name, string? IconUrl,
        string? WebUrl, bool Pack, bool Known);
}
