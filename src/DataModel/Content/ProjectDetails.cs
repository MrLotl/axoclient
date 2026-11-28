namespace AxoClient.DataModel.Content
{
    /// <summary>
    /// Profilseite eines Projekts (Mod, Pack, Shader) für die Anzeige im Launcher: Beschreibung, Galerie, Links.
    /// </summary>
    /// <param name="Body">Lange Beschreibung: Markdown (Modrinth) oder HTML (CurseForge), ungefiltert vom Anbieter;
    /// die Oberfläche bereinigt sie vor der Anzeige.</param>
    /// <param name="BodyIsHtml">true bei HTML (CurseForge), sonst Markdown.</param>
    /// <param name="ClientSide">Modrinth: <c>required</c>, <c>optional</c>, <c>unsupported</c> oder <c>unknown</c>.</param>
    public sealed record ProjectDetails(
        ContentProject Project,
        string Body,
        bool BodyIsHtml,
        IReadOnlyList<ProjectImage> Gallery,
        IReadOnlyList<ProjectLink> Links,
        string? License,
        long Followers,
        DateTimeOffset? Published,
        string? ClientSide,
        string? ServerSide);

    public sealed record ProjectImage(string Url, string? Title, string? Description);

    /// <param name="Kind"><c>source</c>, <c>issues</c>, <c>wiki</c>, <c>discord</c>, <c>website</c> oder <c>donation</c>.</param>
    public sealed record ProjectLink(string Kind, string Url, string? Label = null);
}
