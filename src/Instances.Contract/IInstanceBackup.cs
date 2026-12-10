using AxoClient.Common;
using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IInstanceBackup
    {
        Task Export(string instanceId, string targetPath, JobContext job);

        Task<Instance> Import(string archivePath, JobContext job);
    }
}
