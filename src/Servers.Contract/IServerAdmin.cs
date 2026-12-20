using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Servers;

namespace AxoClient.Servers.Contract
{
    public interface IServerAdmin
    {
        Task<ServerPlayers> Players(string id, CancellationToken cancellationToken = default);

        Task<ServerPlayers> PlayerAction(string id, string action, string? name, CancellationToken cancellationToken = default);

        Task AddToWhitelist(string id, IReadOnlyList<string> names, CancellationToken cancellationToken = default);

        Task<ModConfigDocument> ReadPropertiesFile(string id, CancellationToken cancellationToken = default);

        Task<ModConfigDocument> SavePropertiesFile(string id, string text, string version, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ModConfigBackup>> PropertiesBackups(string id, CancellationToken cancellationToken = default);

        Task<ModConfigDocument> RestorePropertiesFile(string id, string backupId, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ServerAddon>> Addons(string id, CancellationToken cancellationToken = default);

        Task<SearchPage> SearchAddons(string id, string text, SearchSort sort, IReadOnlyList<string> categories, int page, int pageSize,
            CancellationToken cancellationToken = default);

        Task InstallAddon(string id, string projectId, string? versionId, JobContext job);

        Task<IReadOnlyList<ServerAddonUpdate>> AddonUpdates(string id, CancellationToken cancellationToken = default);

        Task UpdateAddons(string id, IReadOnlyList<ServerAddonUpdate> updates, JobContext job);

        Task SetAddonEnabled(string id, string file, bool enabled, CancellationToken cancellationToken = default);

        Task RemoveAddon(string id, string file, CancellationToken cancellationToken = default);
    }
}
