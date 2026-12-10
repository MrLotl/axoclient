using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;

namespace AxoClient.Content.Contract
{
    public interface IContentProvider
    {
        string Source { get; }

        bool IsAvailable { get; }

        Task<SearchPage> Search(SearchQuery query, CancellationToken cancellationToken);

        Task<ContentProject> GetProject(string id, CancellationToken cancellationToken);

        Task<ProjectDetails> GetDetails(string id, CancellationToken cancellationToken);

        Task<IReadOnlyDictionary<string, ContentProject>> GetProjects(IEnumerable<string> ids, CancellationToken cancellationToken);

        Task<IReadOnlyList<ContentVersion>> GetVersions(string projectId, string? minecraftVersion, LoaderType? loader,
            ProjectKind kind, CancellationToken cancellationToken);

        Task<ContentVersion?> GetVersion(string versionId, CancellationToken cancellationToken);

        Task<IReadOnlyDictionary<string, ContentVersion>> Identify(IReadOnlyCollection<LocalFileHash> files, CancellationToken cancellationToken);
    }
}
