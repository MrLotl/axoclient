using AxoClient.Common;
using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IWorldManager
    {
        Task<IReadOnlyList<WorldInfo>> List(string instanceId, CancellationToken cancellationToken = default);

        Task<int> Count(string savesDirectory);

        string? IconPath(string instanceId, string folder);

        Task<string> WorldDirectory(string instanceId, string folder);

        Task<BackupInfo> Backup(string instanceId, string folder, JobContext job);

        Task<int> BackupAll(string instanceId, JobContext job);

        Task<IReadOnlyList<BackupInfo>> ListBackups(string instanceId);

        Task<string> RestoreBackup(string instanceId, string backupFile, JobContext job);

        Task DeleteBackup(string instanceId, string backupFile, CancellationToken cancellationToken = default);

        Task<string> Import(string instanceId, string zipPath, JobContext job);

        Task Delete(string instanceId, string folder, CancellationToken cancellationToken = default);
    }
}
