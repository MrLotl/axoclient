using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;

namespace AxoClient.Content
{
    public sealed class ConfigFolderReader : IConfigFolderReader
    {
        private const int MaxHits = 200;
        private const int MaxFiles = 3000;

        private readonly Dictionary<string, string> _formats = new(StringComparer.OrdinalIgnoreCase)
        {
            [".toml"] = "toml",
            [".json"] = "json",
            [".json5"] = "json5",
            [".jsonc"] = "json5",
            [".properties"] = "properties",
            [".yml"] = "yaml",
            [".yaml"] = "yaml",
            [".cfg"] = "text",
            [".conf"] = "text",
            [".ini"] = "text",
            [".txt"] = "text",
            [".snbt"] = "text"
        };

        // Hier legen Plugins Daten statt Einstellungen ab, zum Beispiel eine Datei je Spieler.
        private readonly HashSet<string> _dataFolders = new(StringComparer.OrdinalIgnoreCase)
        {
            "userdata", "playerdata", "cache", "libs", "libraries", ".paper-remapped", "web", "tiles"
        };

        private readonly IPathGuard _pathGuard;

        public ConfigFolderReader(IPathGuard pathGuard)
        {
            _pathGuard = pathGuard;
        }

        public Task<IReadOnlyList<ConfigFileInfo>> List(ConfigFolder folder, CancellationToken cancellationToken) =>
            Task.Run<IReadOnlyList<ConfigFileInfo>>(() =>
            {
                var result = new List<ConfigFileInfo>();
                foreach (var name in folder.RootFiles)
                {
                    add(folder, new FileInfo(Path.Combine(folder.Directory, name)), result);
                }

                foreach (var root in folder.Roots)
                {
                    collect(folder, new DirectoryInfo(Path.Combine(folder.Directory, root)), result, cancellationToken);
                }

                return result;
            }, cancellationToken);

        private void collect(ConfigFolder folder, DirectoryInfo directory, List<ConfigFileInfo> result, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return;
            }

            var options = new EnumerationOptions { IgnoreInaccessible = true };
            foreach (var file in directory.EnumerateFiles("*", options))
            {
                if (result.Count >= MaxFiles)
                {
                    return;
                }

                add(folder, file, result);
            }

            foreach (var child in directory.EnumerateDirectories("*", options).Where(child => !_dataFolders.Contains(child.Name)))
            {
                collect(folder, child, result, cancellationToken);
            }
        }

        private void add(ConfigFolder folder, FileInfo file, List<ConfigFileInfo> result)
        {
            if (file.Exists && _formats.TryGetValue(file.Extension, out var format) && file.Length <= ConfigFileStore.MaxFileBytes)
            {
                result.Add(new ConfigFileInfo(Path.GetRelativePath(folder.Directory, file.FullName).Replace('\\', '/'), format, file.Length, file.LastWriteTimeUtc));
            }
        }

        public async Task<IReadOnlyList<ModConfigHit>> Search(ConfigFolder folder, string query, CancellationToken cancellationToken)
        {
            var needle = query.Trim();
            if (needle.Length < 2)
            {
                return [];
            }

            var hits = new List<ModConfigHit>();
            foreach (var file in await List(folder, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string[] lines;
                try
                {
                    lines = await File.ReadAllLinesAsync(Path.Combine(folder.Directory, file.Path), cancellationToken);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                for (var index = 0; index < lines.Length; index++)
                {
                    if (!lines[index].Contains(needle, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var text = lines[index].Trim();
                    hits.Add(new ModConfigHit(file.Path, index + 1, text.Length > 160 ? text[..160] + "…" : text));
                    if (hits.Count >= MaxHits)
                    {
                        return hits;
                    }
                }
            }

            return hits;
        }

        public async Task<ConfigFile> Resolve(ConfigFolder folder, string path)
        {
            var normalized = path.Replace('\\', '/');
            var parts = normalized.Split('/', 2);
            var allowed = parts.Length == 2 ? folder.Roots.Contains(parts[0]) : folder.RootFiles.Contains(normalized);
            var parent = parts.Length == 2 ? Path.Combine(folder.Directory, parts[0]) : folder.Directory;
            if (!allowed || !_formats.TryGetValue(Path.GetExtension(normalized), out var format)
                || _pathGuard.ResolveInside(parent, parts[^1]) is not { } fullPath
                || !await _pathGuard.IsInside(folder.Directory, fullPath))
            {
                throw new AxoException("errors.invalidInput");
            }

            return new ConfigFile(normalized, format, fullPath, Path.Combine(folder.BackupDirectory, normalized.Replace("/", "__")));
        }
    }
}
