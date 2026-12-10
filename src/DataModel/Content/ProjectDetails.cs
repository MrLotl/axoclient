namespace AxoClient.DataModel.Content
{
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

    public sealed record ProjectLink(string Kind, string Url, string? Label = null);
}
