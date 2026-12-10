using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    public interface IModConfigManager
    {
        Task<IReadOnlyList<ModConfigFile>> List(string instanceId, CancellationToken cancellationToken);

        Task<ModConfigDocument> Read(string instanceId, string path);

        Task<ModConfigDocument> Save(string instanceId, string path, string text, string version);

        Task<IReadOnlyList<ModConfigBackup>> Backups(string instanceId, string path);

        Task<ModConfigDocument> Restore(string instanceId, string path, string backupId);

        Task<IReadOnlyList<ModConfigHit>> Search(string instanceId, string query, CancellationToken cancellationToken);

        Task<string> FullPath(string instanceId, string path);
    }
}
