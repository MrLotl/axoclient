using System.Text.Json;
using System.Text.Json.Nodes;

namespace AxoClient.Remote.Hosts
{
    // Gekoppelte Rechner, auf denen das Server-Programm läuft. Die IDs ihrer Server heißen hier "<rechner>.<server>".
    // Der Punkt kommt in eigenen IDs nie vor, damit ist jede Nachricht eindeutig.
    public interface IRemoteHosts
    {
        IReadOnlyList<RemoteHostView> Hosts { get; }

        Task Start();

        Task<RemoteHostView> Pair(string code, CancellationToken cancellationToken);

        Task Update(string id, string name, string? address);

        Task Remove(string id);

        Task<IReadOnlyList<JsonObject>> Servers();

        Task<IReadOnlyList<JsonObject>> ConsoleSources();

        // null: Die Nachricht gilt diesem PC.
        Task<object?>? Forward(string type, JsonElement data, CancellationToken cancellationToken);

        Task<string?> Log(string key, int max);

        Task<(string Name, string Version)?> Invite(string serverId, IReadOnlyList<string> whitelist);

        Task<byte[]?> Image(string serverId, bool banner, string version);
    }
}
