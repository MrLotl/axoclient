using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Servers;
using AxoClient.Servers.Contract;

namespace AxoClient.Servers
{
    public sealed class ServerConfigManager : IServerConfigManager
    {
        private readonly AppPaths _paths;
        private readonly ILocalServerManager _servers;
        private readonly IServerAdmin _admin;
        private readonly IConfigFolderReader _folders;
        private readonly IConfigFileStore _files;

        public ServerConfigManager(AppPaths paths, ILocalServerManager servers, IServerAdmin admin, IConfigFolderReader folders, IConfigFileStore files)
        {
            _paths = paths;
            _servers = servers;
            _admin = admin;
            _folders = folders;
            _files = files;
        }

        private async Task<(ConfigFolder Folder, ServerSoftware Software)> folderOf(string id, CancellationToken cancellationToken = default)
        {
            var server = await _servers.Get(id, cancellationToken);
            (string[] Roots, string[] Files) places = server.Software switch
            {
                ServerSoftware.Paper => (["plugins", "config"], ["bukkit.yml", "spigot.yml", "paper.yml", "commands.yml", "help.yml", "permissions.yml"]),
                ServerSoftware.Velocity => (["plugins"], ["velocity.toml"]),
                ServerSoftware.Fabric => (["config"], []),
                _ => throw new AxoException("localServers.addons.unsupported")
            };
            return (new ConfigFolder(_paths.ServerData(id), Path.Combine(_paths.Server(id), "config-backups"), places.Roots, places.Files), server.Software);
        }

        private async Task<ConfigFile> resolve(string id, string path) => await _folders.Resolve((await folderOf(id)).Folder, path);

        public async Task<IReadOnlyList<ModConfigFile>> List(string id, CancellationToken cancellationToken)
        {
            var (folder, software) = await folderOf(id, cancellationToken);
            var addons = await _admin.Addons(id, cancellationToken);
            return (await _folders.List(folder, cancellationToken))
                .Select(file =>
                {
                    var (name, icon) = ownerOf(file.Path, software, addons);
                    return new ModConfigFile(file.Path, file.Format, file.Size, file.Modified, name, icon);
                })
                .OrderBy(file => file.ModName == null)
                .ThenBy(file => file.ModName ?? file.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // Ein Plugin legt seine Dateien in einen Ordner mit seinem Namen. Dateien außerhalb gehören zum Server selbst.
        private static (string? Name, string? Icon) ownerOf(string path, ServerSoftware software, IReadOnlyList<ServerAddon> addons)
        {
            var parts = path.Split('/');
            if (software != ServerSoftware.Fabric && parts[0] != "plugins")
            {
                return (software.ToString(), null);
            }

            var key = normalize(parts.Length > 2 ? parts[1] : Path.GetFileNameWithoutExtension(parts[^1]));
            if (key.Length < 3)
            {
                return (null, null);
            }

            var addon = addons.FirstOrDefault(entry => normalize(entry.Name) == key)
                        ?? addons.FirstOrDefault(entry => normalize(entry.File).StartsWith(key, StringComparison.Ordinal));
            return (addon?.Name, addon?.IconUrl);
        }

        private static string normalize(string value) => new(value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        public async Task<ModConfigDocument> Read(string id, string path) => await _files.Read(await resolve(id, path));

        public async Task<ModConfigDocument> Save(string id, string path, string text, string version) =>
            await _files.Save(await resolve(id, path), text, version);

        public async Task<IReadOnlyList<ModConfigBackup>> Backups(string id, string path) => await _files.Backups(await resolve(id, path));

        public async Task<ModConfigDocument> Restore(string id, string path, string backupId) => await _files.Restore(await resolve(id, path), backupId);

        public async Task<IReadOnlyList<ModConfigHit>> Search(string id, string query, CancellationToken cancellationToken) =>
            await _folders.Search((await folderOf(id, cancellationToken)).Folder, query, cancellationToken);

        public async Task<string> FullPath(string id, string path) => (await resolve(id, path)).FullPath;
    }
}
