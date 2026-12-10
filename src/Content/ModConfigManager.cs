using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;

namespace AxoClient.Content
{
    public sealed class ModConfigManager : IModConfigManager
    {
        private const long MaxFileBytes = 2 * 1024 * 1024;
        private const int KeptBackups = 10;
        private const int MaxHits = 200;
        private readonly string[] _roots = ["config", "defaultconfigs"];
        private readonly string[] _suffixes = ["-client", "-common", "-server", "_client", "_common", "_server", "-forge", "-fabric", "-neoforge", "-config", "_config"];
        private readonly Dictionary<string, string> _formats = new(StringComparer.OrdinalIgnoreCase)
        {
            [".toml"] = "toml",
            [".json"] = "json",
            [".json5"] = "json5",
            [".jsonc"] = "json5",
            [".properties"] = "properties",
            [".cfg"] = "text",
            [".conf"] = "text",
            [".ini"] = "text",
            [".txt"] = "text",
            [".yml"] = "text",
            [".yaml"] = "text",
            [".snbt"] = "text"
        };

        private readonly AppPaths _paths;
        private readonly ITextHelper _textHelper;
        private readonly IPathGuard _pathGuard;
        private readonly IContentManager _content;
        private readonly IAppLog _appLog;

        public ModConfigManager(AppPaths paths, ITextHelper textHelper, IPathGuard pathGuard, IContentManager content, IAppLog appLog)
        {
            _paths = paths;
            _textHelper = textHelper;
            _pathGuard = pathGuard;
            _content = content;
            _appLog = appLog;
        }

        public async Task<IReadOnlyList<ModConfigFile>> List(string instanceId, CancellationToken cancellationToken)
        {
            var gameDirectory = _paths.GameDirectory(_textHelper.RequireId(instanceId));
            var mods = await modsByKey(instanceId, cancellationToken);
            var result = new List<ModConfigFile>();
            foreach (var root in _roots)
            {
                var directory = Path.Combine(gameDirectory, root);
                if (!Directory.Exists(directory))
                {
                    continue;
                }

                foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    if (!_formats.TryGetValue(file.Extension, out var format) || file.Length > MaxFileBytes)
                    {
                        continue;
                    }

                    var relative = Path.GetRelativePath(gameDirectory, file.FullName).Replace('\\', '/');
                    var mod = await modFor(relative, mods);
                    result.Add(new ModConfigFile(relative, format, file.Length, file.LastWriteTimeUtc, mod?.Name, mod?.IconUrl));
                }
            }

            return result.OrderBy(file => file.ModName == null).ThenBy(file => file.ModName ?? file.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public async Task<ModConfigDocument> Read(string instanceId, string path)
        {
            var (fullPath, format) = await resolve(instanceId, path);
            if (!File.Exists(fullPath))
            {
                throw new AxoException("errors.notFound");
            }

            return await document(path, format, fullPath);
        }

        public async Task<ModConfigDocument> Save(string instanceId, string path, string text, string version)
        {
            var (fullPath, format) = await resolve(instanceId, path);
            if (!File.Exists(fullPath))
            {
                throw new AxoException("errors.notFound");
            }

            var current = await File.ReadAllBytesAsync(fullPath);
            if (await versionOf(current) != version)
            {
                throw new AxoException("modConfig.errors.changed");
            }

            var hasBom = current.Length >= 3 && current[0] == 0xEF && current[1] == 0xBB && current[2] == 0xBF;
            var bytes = new UTF8Encoding(hasBom).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();
            if (bytes.LongLength > MaxFileBytes)
            {
                throw new AxoException("modConfig.errors.tooLarge");
            }

            if (format == "json")
            {
                await validateJson(text);
            }

            if (!bytes.AsSpan().SequenceEqual(current))
            {
                await backup(instanceId, path, current);
                var temporary = fullPath + ".axo-tmp";
                await File.WriteAllBytesAsync(temporary, bytes);
                File.Move(temporary, fullPath, overwrite: true);
            }

            return await document(path, format, fullPath);
        }

        public async Task<IReadOnlyList<ModConfigBackup>> Backups(string instanceId, string path)
        {
            await resolve(instanceId, path);
            var directory = await backupDirectory(instanceId, path);
            if (!Directory.Exists(directory))
            {
                return [];
            }

            return new DirectoryInfo(directory).EnumerateFiles("*.bak")
                .OrderByDescending(file => file.Name, StringComparer.Ordinal)
                .Select(file => new ModConfigBackup(Path.GetFileNameWithoutExtension(file.Name), file.CreationTimeUtc, file.Length))
                .ToList();
        }

        public async Task<ModConfigDocument> Restore(string instanceId, string path, string backupId)
        {
            var (fullPath, format) = await resolve(instanceId, path);
            if (!_pathGuard.IsSafeFileName(backupId + ".bak"))
            {
                throw new AxoException("errors.invalidInput");
            }

            var source = Path.Combine(await backupDirectory(instanceId, path), backupId + ".bak");
            if (!File.Exists(source))
            {
                throw new AxoException("errors.notFound");
            }

            var restored = await File.ReadAllBytesAsync(source);
            if (File.Exists(fullPath))
            {
                await backup(instanceId, path, await File.ReadAllBytesAsync(fullPath));
            }

            var temporary = fullPath + ".axo-tmp";
            await File.WriteAllBytesAsync(temporary, restored);
            File.Move(temporary, fullPath, overwrite: true);
            return await document(path, format, fullPath);
        }

        public async Task<IReadOnlyList<ModConfigHit>> Search(string instanceId, string query, CancellationToken cancellationToken)
        {
            var needle = query.Trim();
            if (needle.Length < 2)
            {
                return [];
            }

            var gameDirectory = _paths.GameDirectory(_textHelper.RequireId(instanceId));
            var hits = new List<ModConfigHit>();
            foreach (var file in await List(instanceId, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string[] lines;
                try
                {
                    lines = await File.ReadAllLinesAsync(Path.Combine(gameDirectory, file.Path), cancellationToken);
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

        public async Task<string> FullPath(string instanceId, string path)
        {
            var (fullPath, _) = await resolve(instanceId, path);
            return fullPath;
        }

        private async Task<(string FullPath, string Format)> resolve(string instanceId, string path)
        {
            var gameDirectory = _paths.GameDirectory(_textHelper.RequireId(instanceId));
            var normalized = path.Replace('\\', '/');
            var root = normalized.Split('/', 2)[0];
            if (!_roots.Contains(root) || !_formats.TryGetValue(Path.GetExtension(normalized), out var format)
                || _pathGuard.ResolveInside(Path.Combine(gameDirectory, root), normalized[(root.Length + 1)..]) is not { } fullPath
                || !await _pathGuard.IsInside(gameDirectory, fullPath))
            {
                throw new AxoException("errors.invalidInput");
            }

            return (fullPath, format);
        }

        private async Task<ModConfigDocument> document(string path, string format, string fullPath)
        {
            var info = new FileInfo(fullPath);
            if (info.Length > MaxFileBytes)
            {
                throw new AxoException("modConfig.errors.tooLarge");
            }

            var bytes = await File.ReadAllBytesAsync(fullPath);
            var text = new UTF8Encoding(false).GetString(bytes);
            if (text.Length > 0 && text[0] == '﻿')
            {
                text = text[1..];
            }

            return new ModConfigDocument(path.Replace('\\', '/'), format, text, await versionOf(bytes), info.LastWriteTimeUtc);
        }

        private Task<string> versionOf(byte[] bytes) => Task.FromResult(Convert.ToHexString(SHA256.HashData(bytes))[..16].ToLowerInvariant());

        private Task validateJson(string text)
        {
            try
            {
                using var _ = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            }
            catch (JsonException exception)
            {
                throw new AxoException("modConfig.errors.invalidJson", new() { ["line"] = (exception.LineNumber ?? 0) + 1 });
            }

            return Task.CompletedTask;
        }

        private Task<string> backupDirectory(string instanceId, string path)
        {
            var key = path.Replace('\\', '/').Replace("/", "__");
            return Task.FromResult(Path.Combine(_paths.Instance(_textHelper.RequireId(instanceId)), "config-backups", key));
        }

        private async Task backup(string instanceId, string path, byte[] content)
        {
            try
            {
                var directory = await backupDirectory(instanceId, path);
                Directory.CreateDirectory(directory);
                var name = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".bak";
                await File.WriteAllBytesAsync(Path.Combine(directory, name), content);
                foreach (var old in new DirectoryInfo(directory).EnumerateFiles("*.bak").OrderByDescending(file => file.Name, StringComparer.Ordinal).Skip(KeptBackups))
                {
                    old.Delete();
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _appLog.Warn("Sicherung der Mod-Einstellung fehlgeschlagen", exception);
                throw new AxoException("modConfig.errors.backupFailed", inner: exception);
            }
        }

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
