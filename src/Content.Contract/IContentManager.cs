using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;

namespace AxoClient.Content.Contract
{
    public interface IContentManager
    {
        Task<string> Folder(string instanceId, ContentType type);

        Task<IReadOnlyList<ContentItem>> List(string instanceId, ContentType type, CancellationToken cancellationToken = default);

        Task<ContentDocument> Sync(string instanceId, CancellationToken cancellationToken = default);

        Task IdentifyLocal(string instanceId, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<string>> Install(string instanceId, ContentType type, InstallRequest request,
        JobContext job, bool ignoreModLock = false);

        Task<string> AddLocalFile(string instanceId, ContentType type, string sourcePath, CancellationToken cancellationToken = default);

        Task SetEnabled(string instanceId, ContentType type, string file, bool enabled, CancellationToken cancellationToken = default);

        Task SetEnabledMany(string instanceId, ContentType type, IReadOnlyCollection<string> files, bool enabled, CancellationToken cancellationToken = default);

        Task Remove(string instanceId, ContentType type, IReadOnlyCollection<string> files, CancellationToken cancellationToken = default);

        Task<ModLock> SetModLock(string instanceId, ModLockLevel level, bool adoptCurrent, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ContentVersion>> VersionsFor(string instanceId, ContentType type, string file,
        bool allMinecraftVersions, CancellationToken cancellationToken = default);

        Task<ModAdaptResult> AdaptMods(string instanceId, JobContext job);

        Task Change(string instanceId, Func<ContentDocument, Task> change, CancellationToken cancellationToken = default);

        Task<ProjectKind> ToKind(ContentType type);

        Task<bool> SupportsMods(Instance instance);

        Task Rollback(string instanceId, ContentType type, string file, CancellationToken cancellationToken = default);

        Task<bool> IsContentFile(ContentType type, string name);

        Task<string> BaseName(string name);
    }
}
