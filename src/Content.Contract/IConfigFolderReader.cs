using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    // Findet und durchsucht die Einstellungsdateien eines Ordners, für Mods einer Instanz genauso wie für Plugins eines Servers.
    public interface IConfigFolderReader
    {
        Task<IReadOnlyList<ConfigFileInfo>> List(ConfigFolder folder, CancellationToken cancellationToken);

        Task<IReadOnlyList<ModConfigHit>> Search(ConfigFolder folder, string query, CancellationToken cancellationToken);

        Task<ConfigFile> Resolve(ConfigFolder folder, string path);
    }
}
