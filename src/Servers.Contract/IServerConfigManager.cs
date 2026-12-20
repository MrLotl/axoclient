using AxoClient.DataModel.Content;

namespace AxoClient.Servers.Contract
{
    // Einstellungsdateien der Plugins bzw. Mods eines lokalen Servers.
    public interface IServerConfigManager
    {
        Task<IReadOnlyList<ModConfigFile>> List(string id, CancellationToken cancellationToken);

        Task<ModConfigDocument> Read(string id, string path);

        Task<ModConfigDocument> Save(string id, string path, string text, string version);

        Task<IReadOnlyList<ModConfigBackup>> Backups(string id, string path);

        Task<ModConfigDocument> Restore(string id, string path, string backupId);

        Task<IReadOnlyList<ModConfigHit>> Search(string id, string query, CancellationToken cancellationToken);

        Task<string> FullPath(string id, string path);
    }
}
