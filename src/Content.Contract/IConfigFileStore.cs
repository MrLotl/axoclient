using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    // Liest und speichert eine einzelne Einstellungsdatei für den eingebauten Editor, mit Sicherung vor jeder Änderung.
    public interface IConfigFileStore
    {
        Task<ModConfigDocument> Read(ConfigFile file);

        Task<ModConfigDocument> Save(ConfigFile file, string text, string version);

        Task<IReadOnlyList<ModConfigBackup>> Backups(ConfigFile file);

        Task<ModConfigDocument> Restore(ConfigFile file, string backupId);
    }
}
