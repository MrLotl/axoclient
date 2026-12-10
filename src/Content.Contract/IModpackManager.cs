using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;

namespace AxoClient.Content.Contract
{
    public interface IModpackManager
    {
        Task<Instance> InstallFromSource(string source, string projectId, string? versionId, JobContext job);

        Task<Instance> ImportMrpack(string packPath, JobContext job, string? nameOverride = null);

        Task Update(string instanceId, string versionId, JobContext job);

        Task ExportMrpack(string instanceId, string targetPath, JobContext job);

        Task<IReadOnlyList<ContentVersion>> Versions(string source, string projectId, CancellationToken cancellationToken);
    }
}
