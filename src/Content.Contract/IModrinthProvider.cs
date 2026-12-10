using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;

namespace AxoClient.Content.Contract
{
    public interface IModrinthProvider : IContentProvider
    {
        Task<string> ProjectType(ProjectKind kind);

        Task<IReadOnlyDictionary<string, string>> ServerSides(IEnumerable<string> ids, CancellationToken cancellationToken);

        Task<IReadOnlyDictionary<string, ContentVersion>> GetVersionsByIds(IEnumerable<string> ids, CancellationToken cancellationToken);

        Task<IReadOnlyDictionary<string, ContentVersion>> LatestForHashes(IReadOnlyCollection<string> sha1,
        string minecraftVersion, LoaderType? loader, ProjectKind kind, CancellationToken cancellationToken);

        Task<string[]> LoaderCategories(LoaderType loader);
    }
}
