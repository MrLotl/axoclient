using AxoClient.Common;
using AxoClient.DataModel.Servers;

namespace AxoClient.Servers.Contract
{
    public interface IServerAdmin
    {
        Task<ServerPlayers> Players(string id, CancellationToken cancellationToken = default);

        Task<ServerPlayers> PlayerAction(string id, string action, string? name, CancellationToken cancellationToken = default);

        Task<IReadOnlyDictionary<string, string>> Properties(string id, CancellationToken cancellationToken = default);

        Task<IReadOnlyDictionary<string, string>> SaveProperties(string id, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ServerAddon>> Addons(string id, CancellationToken cancellationToken = default);

        Task<ServerAddonPage> SearchAddons(string id, string text, int page, CancellationToken cancellationToken = default);

        Task InstallAddon(string id, string projectId, JobContext job);

        Task SetAddonEnabled(string id, string file, bool enabled, CancellationToken cancellationToken = default);

        Task RemoveAddon(string id, string file, CancellationToken cancellationToken = default);
    }
}
