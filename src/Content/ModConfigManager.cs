using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;

namespace AxoClient.Content
{
    public sealed class ModConfigManager : IModConfigManager
    {
        private readonly string[] _suffixes = ["-client", "-common", "-server", "_client", "_common", "_server", "-forge", "-fabric", "-neoforge", "-config", "_config"];

        private readonly AppPaths _paths;
        private readonly ITextHelper _textHelper;
        private readonly IConfigFolderReader _folders;
        private readonly IContentManager _content;
        private readonly IConfigFileStore _files;
        private readonly IAppLog _appLog;

        public ModConfigManager(AppPaths paths, ITextHelper textHelper, IConfigFolderReader folders, IContentManager content, IConfigFileStore files, IAppLog appLog)
        {
            _paths = paths;
            _textHelper = textHelper;
            _folders = folders;
            _content = content;
            _files = files;
            _appLog = appLog;
        }

        public async Task<IReadOnlyList<ModConfigFile>> List(string instanceId, CancellationToken cancellationToken)
        {
            var mods = await modsByKey(instanceId, cancellationToken);
            var result = new List<ModConfigFile>();
            foreach (var file in await _folders.List(folderOf(instanceId), cancellationToken))
            {
                var mod = await modFor(file.Path, mods);
                result.Add(new ModConfigFile(file.Path, file.Format, file.Size, file.Modified, mod?.Name, mod?.IconUrl));
            }

            return result.OrderBy(file => file.ModName == null).ThenBy(file => file.ModName ?? file.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public async Task<ModConfigDocument> Read(string instanceId, string path) => await _files.Read(await resolve(instanceId, path));

        public async Task<ModConfigDocument> Save(string instanceId, string path, string text, string version) =>
            await _files.Save(await resolve(instanceId, path), text, version);

        public async Task<IReadOnlyList<ModConfigBackup>> Backups(string instanceId, string path) => await _files.Backups(await resolve(instanceId, path));

        public async Task<ModConfigDocument> Restore(string instanceId, string path, string backupId) =>
            await _files.Restore(await resolve(instanceId, path), backupId);

        public async Task<IReadOnlyList<ModConfigHit>> Search(string instanceId, string query, CancellationToken cancellationToken) =>
            await _folders.Search(folderOf(instanceId), query, cancellationToken);

        public async Task<string> FullPath(string instanceId, string path) => (await resolve(instanceId, path)).FullPath;

        private ConfigFolder folderOf(string instanceId) => new(_paths.GameDirectory(_textHelper.RequireId(instanceId)),
            Path.Combine(_paths.Instance(instanceId), "config-backups"), ["config", "defaultconfigs"], []);

        private async Task<ConfigFile> resolve(string instanceId, string path) => await _folders.Resolve(folderOf(instanceId), path);

        private async Task<Dictionary<string, ContentEntry>> modsByKey(string instanceId, CancellationToken cancellationToken)
        {
            var result = new Dictionary<string, ContentEntry>();
            try
            {
                var document = await _content.Sync(instanceId, cancellationToken);
                foreach (var mod in await document.ListOf(ContentType.Mod))
                {
                    foreach (var key in new[] { mod.Meta?.ModId, mod.Name })
                    {
                        if (key != null && await normalize(key) is { Length: >= 3 } normalized)
                        {
                            result.TryAdd(normalized, mod);
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or AxoException)
            {
                _appLog.Warn("Mods für Mod-Einstellungen nicht lesbar", exception);
            }

            return result;
        }

        private async Task<ContentEntry?> modFor(string relative, Dictionary<string, ContentEntry> mods)
        {
            var parts = relative.Split('/');
            var candidates = parts.Length > 2 ? new[] { parts[1], Path.GetFileNameWithoutExtension(parts[^1]) } : [Path.GetFileNameWithoutExtension(parts[^1])];
            foreach (var candidate in candidates)
            {
                var name = candidate.ToLowerInvariant();
                foreach (var suffix in _suffixes)
                {
                    if (name.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        name = name[..^suffix.Length];
                        break;
                    }
                }

                if (mods.TryGetValue(await normalize(name), out var mod))
                {
                    return mod;
                }
            }

            return null;
        }

        private Task<string> normalize(string value) =>
            Task.FromResult(new string(value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()));
    }
}
