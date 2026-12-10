using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;

namespace AxoClient.Content
{
    public sealed class ShaderOptionsManager : IShaderOptionsManager
    {
        private const string MissingVersion = "none";
        private readonly string[] _sourceExtensions = [".glsl", ".fsh", ".vsh", ".gsh", ".csh", ".tcs", ".tes", ".inc", ".comp"];
        private readonly string[] _settingsFiles = ["iris.properties", "oculus.properties"];
        private readonly Regex _reference = new(@"#\s*(?:ifdef|ifndef)\s+(\w+)|defined\s*\(?\s*(\w+)", RegexOptions.Compiled);
        private readonly Regex _toggle = new(@"^\s*(//+\s*)?#\s*define\s+(\w+)\s*(?://(.*))?$", RegexOptions.Compiled);
        private readonly Regex _value = new(@"^\s*#\s*define\s+(\w+)\s+([^\s/]+)\s*//\s*\[([^\]]*)\](.*)$", RegexOptions.Compiled);
        private readonly Regex _constant = new(@"^\s*const\s+\w+\s+(\w+)\s*=\s*([^;]+?)\s*;\s*//\s*\[([^\]]*)\](.*)$", RegexOptions.Compiled);
        private readonly Regex _formatting = new("§[0-9a-fk-orA-FK-OR]", RegexOptions.Compiled);

        private readonly ITextHelper _textHelper;
        private readonly IPathGuard _pathGuard;
        private readonly IContentManager _content;
        private readonly AppPaths _paths;

        public ShaderOptionsManager(ITextHelper textHelper, IPathGuard pathGuard, IContentManager content, AppPaths paths)
        {
            _textHelper = textHelper;
            _pathGuard = pathGuard;
            _content = content;
            _paths = paths;
        }

        public async Task<IReadOnlyList<ShaderPackInfo>> List(string instanceId)
        {
            var folder = await _content.Folder(_textHelper.RequireId(instanceId), ContentType.ShaderPack);
            var active = await activePack(instanceId);
            if (!Directory.Exists(folder))
            {
                return [];
            }

            var packs = new List<ShaderPackInfo>();
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                var isPack = entry is DirectoryInfo directory
                    ? Directory.Exists(Path.Combine(directory.FullName, "shaders"))
                    : entry.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase);
                if (isPack)
                {
                    packs.Add(new ShaderPackInfo(entry.Name, string.Equals(entry.Name, active, StringComparison.OrdinalIgnoreCase)));
                }
            }

            return packs.OrderByDescending(pack => pack.Active).ThenBy(pack => pack.File, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public async Task<ShaderOptionsDocument> Read(string instanceId, string file)
        {
            var path = await packPath(instanceId, file);
            var sources = await readPack(path);
            return await build(file, sources, path + ".txt");
        }

        public async Task<ShaderOptionsDocument> Save(string instanceId, string file, IReadOnlyDictionary<string, string> values, string version)
        {
            var path = await packPath(instanceId, file);
            var settingsPath = path + ".txt";
            if (await versionOf(settingsPath) != version)
            {
                throw new AxoException("shaderOptions.errors.changed");
            }

            var document = await build(file, await readPack(path), settingsPath);
            var options = document.Options.ToDictionary(option => option.Name);
            var lines = new List<string>();
            foreach (var (name, value) in values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (!options.TryGetValue(name, out var option))
                {
                    continue;
                }

                var normalized = option.Toggle ? (value == "true" ? "true" : "false") : value.Trim();
                if (!option.Toggle && (normalized.Length == 0 || normalized.Contains('\n') || normalized.Contains('=')))
                {
                    throw new AxoException("errors.invalidInput");
                }

                if (normalized != option.Default)
                {
                    lines.Add($"{name}={normalized}");
                }
            }

            if (lines.Count == 0)
            {
                if (File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            else
            {
                var temporary = settingsPath + ".axo-tmp";
                await File.WriteAllTextAsync(temporary, string.Join('\n', lines) + "\n", new UTF8Encoding(false));
                File.Move(temporary, settingsPath, overwrite: true);
            }

            return await build(file, await readPack(path), settingsPath);
        }

        private async Task<string> packPath(string instanceId, string file)
        {
            var folder = await _content.Folder(_textHelper.RequireId(instanceId), ContentType.ShaderPack);
            if (!_pathGuard.IsSafeFileName(file))
            {
                throw new AxoException("errors.invalidInput");
            }

            var path = Path.Combine(folder, file);
            if (!File.Exists(path) && !Directory.Exists(Path.Combine(path, "shaders")))
            {
                throw new AxoException("errors.notFound");
            }

            return path;
        }

        private async Task<string?> activePack(string instanceId)
        {
            var config = Path.Combine(_paths.GameDirectory(_textHelper.RequireId(instanceId)), "config");
            foreach (var name in _settingsFiles)
            {
                var path = Path.Combine(config, name);
                if (!File.Exists(path))
                {
                    continue;
                }

                var properties = await parseProperties(await File.ReadAllTextAsync(path));
                if (properties.TryGetValue("enableShaders", out var enabled) && enabled == "false")
                {
                    return null;
                }

                return properties.GetValueOrDefault("shaderPack");
            }

            return null;
        }

        private async Task<Dictionary<string, string>> readPack(string path)
        {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (Directory.Exists(path))
                {
                    var root = Path.Combine(path, "shaders");
                    foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                    {
                        if (await isRelevant(file))
                        {
                            files["shaders/" + Path.GetRelativePath(root, file).Replace('\\', '/')] = await File.ReadAllTextAsync(file);
                        }
                    }

                    return files;
                }

                using var zip = ZipFile.OpenRead(path);
                var prefix = await shaderRoot(zip);
                if (prefix == null)
                {
                    throw new AxoException("shaderOptions.errors.noShaders");
                }

                foreach (var entry in zip.Entries)
                {
                    if (!entry.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || entry.Length > 4 * 1024 * 1024 || !await isRelevant(entry.FullName))
                    {
                        continue;
                    }

                    using var reader = new StreamReader(entry.Open());
                    files["shaders/" + entry.FullName[prefix.Length..]] = await reader.ReadToEndAsync();
                }
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                throw new AxoException("shaderOptions.errors.unreadable", inner: exception);
            }

            return files;
        }

        private Task<string?> shaderRoot(ZipArchive zip)
        {
            string? best = null;
            foreach (var entry in zip.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                var index = 0;
                if (!name.StartsWith("shaders/", StringComparison.OrdinalIgnoreCase))
                {
                    var at = name.IndexOf("/shaders/", StringComparison.OrdinalIgnoreCase);
                    if (at <= 0 || name.LastIndexOf('/', at - 1) >= 0)
                    {
                        continue;
                    }

                    index = at + 1;
                }

                var prefix = name[..(index + "shaders/".Length)];
                if (best == null || prefix.Length < best.Length)
                {
                    best = prefix;
                }
            }

            return Task.FromResult(best);
        }

        private Task<bool> isRelevant(string name)
        {
            var normalized = name.Replace('\\', '/');
            var extension = Path.GetExtension(normalized);
            return Task.FromResult(
                _sourceExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
                || normalized.EndsWith("shaders.properties", StringComparison.OrdinalIgnoreCase)
                || (extension.Equals(".lang", StringComparison.OrdinalIgnoreCase) && normalized.Contains("/lang/", StringComparison.OrdinalIgnoreCase)));
        }

        private async Task<ShaderOptionsDocument> build(string file, Dictionary<string, string> files, string settingsPath)
        {
            var properties = files.FirstOrDefault(pair => pair.Key.Equals("shaders/shaders.properties", StringComparison.OrdinalIgnoreCase)).Value is { } text
                ? await parseProperties(text)
                : new Dictionary<string, string>();
            var lang = await language(files);
            var found = await findOptions(files);
            var sliders = (properties.GetValueOrDefault("sliders") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();

            var options = new List<ShaderOption>();
            foreach (var raw in found)
            {
                var valueLabels = new Dictionary<string, string>();
                foreach (var value in raw.Values)
                {
                    if (lang.TryGetValue($"value.{raw.Name}.{value}", out var label))
                    {
                        valueLabels[value] = label;
                    }
                }

                options.Add(new ShaderOption(
                    raw.Name,
                    raw.Toggle,
                    raw.Default,
                    raw.Values,
                    lang.GetValueOrDefault($"option.{raw.Name}") ?? raw.Name,
                    lang.GetValueOrDefault($"option.{raw.Name}.comment") ?? raw.Comment,
                    sliders.Contains(raw.Name),
                    valueLabels,
                    lang.GetValueOrDefault($"prefix.{raw.Name}"),
                    lang.GetValueOrDefault($"suffix.{raw.Name}")));
            }

            var known = options.Select(option => option.Name).ToHashSet();
            var screens = await buildScreens(properties, lang, known);
            var profiles = await buildProfiles(properties, lang, options);
            var saved = File.Exists(settingsPath) ? await parseProperties(await File.ReadAllTextAsync(settingsPath)) : new Dictionary<string, string>();
            var values = saved.Where(pair => known.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
            return new ShaderOptionsDocument(file, options, screens, profiles, lang.GetValueOrDefault("profile.comment"), values, await versionOf(settingsPath));
        }

        private record RawOption(string Name, bool Toggle, string Default, IReadOnlyList<string> Values, string? Comment);

        private async Task<List<RawOption>> findOptions(Dictionary<string, string> files)
        {
            var references = new HashSet<string>();
            var toggles = new List<RawOption>();
            var result = new List<RawOption>();
            var seen = new HashSet<string>();
            foreach (var (name, content) in files.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!_sourceExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                foreach (var line in await withoutBlockComments(content))
                {
                    foreach (Match reference in _reference.Matches(line))
                    {
                        references.Add(reference.Groups[1].Success ? reference.Groups[1].Value : reference.Groups[2].Value);
                    }

                    var value = _value.Match(line);
                    if (!value.Success)
                    {
                        value = _constant.Match(line);
                    }

                    if (value.Success)
                    {
                        var optionName = value.Groups[1].Value;
                        if (seen.Add(optionName))
                        {
                            var current = value.Groups[2].Value.Trim();
                            var allowed = value.Groups[3].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                            if (!allowed.Contains(current))
                            {
                                allowed.Insert(0, current);
                            }

                            result.Add(new RawOption(optionName, false, current, allowed, await cleanComment(value.Groups[4].Value)));
                        }

                        continue;
                    }

                    if (_toggle.Match(line) is { Success: true } toggle && !seen.Contains(toggle.Groups[2].Value))
                    {
                        seen.Add(toggle.Groups[2].Value);
                        toggles.Add(new RawOption(toggle.Groups[2].Value, true, toggle.Groups[1].Success ? "false" : "true", ["true", "false"], await cleanComment(toggle.Groups[3].Value)));
                    }
                }
            }

            result.AddRange(toggles.Where(option => references.Contains(option.Name)));
            return result;
        }

        private Task<string?> cleanComment(string text)
        {
            var trimmed = text.Trim().TrimStart('/').Trim();
            return Task.FromResult(trimmed.Length == 0 ? null : trimmed);
        }

        private Task<List<string>> withoutBlockComments(string content)
        {
            var lines = new List<string>();
            var inBlock = false;
            foreach (var raw in content.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                var builder = new StringBuilder();
                var index = 0;
                while (index < line.Length)
                {
                    if (inBlock)
                    {
                        var end = line.IndexOf("*/", index, StringComparison.Ordinal);
                        if (end < 0)
                        {
                            index = line.Length;
                            break;
                        }

                        inBlock = false;
                        index = end + 2;
                        continue;
                    }

                    var start = line.IndexOf("/*", index, StringComparison.Ordinal);
                    var lineComment = line.IndexOf("//", index, StringComparison.Ordinal);
                    if (start < 0 || (lineComment >= 0 && lineComment < start))
                    {
                        builder.Append(line, index, line.Length - index);
                        break;
                    }

                    builder.Append(line, index, start - index);
                    inBlock = true;
                    index = start + 2;
                }

                lines.Add(builder.ToString());
            }

            return Task.FromResult(lines);
        }

        private async Task<Dictionary<string, string>> language(Dictionary<string, string> files)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var wanted in new[] { "en_us", "de_de" })
            {
                var match = files.FirstOrDefault(pair => pair.Key.EndsWith($"/lang/{wanted}.lang", StringComparison.OrdinalIgnoreCase));
                if (match.Value == null)
                {
                    continue;
                }

                foreach (var (key, value) in await parseProperties(match.Value))
                {
                    result[key] = _formatting.Replace(value, "").Trim();
                }
            }

            return result;
        }

        private async Task<List<ShaderScreen>> buildScreens(Dictionary<string, string> properties, Dictionary<string, string> lang, HashSet<string> known)
        {
            var definitions = new List<(string Id, List<string> Items)>();
            if (properties.TryGetValue("screen", out var main))
            {
                definitions.Add(("", main.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList()));
            }

            foreach (var (key, value) in properties)
            {
                if (key.StartsWith("screen.", StringComparison.Ordinal) && !key.EndsWith(".columns", StringComparison.Ordinal))
                {
                    definitions.Add((key["screen.".Length..], value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList()));
                }
            }

            if (definitions.Count == 0)
            {
                definitions.Add(("", ["*"]));
            }

            var placed = definitions.SelectMany(definition => definition.Items).Where(known.Contains).ToHashSet();
            var rest = known.Where(name => !placed.Contains(name)).Order(StringComparer.OrdinalIgnoreCase).ToList();
            var screenIds = definitions.Select(definition => definition.Id).ToHashSet();
            var screens = new List<ShaderScreen>();
            foreach (var (id, items) in definitions)
            {
                var resolved = new List<string>();
                foreach (var item in items)
                {
                    if (item == "*")
                    {
                        resolved.AddRange(rest);
                    }
                    else if (item is "<empty>" or "<profile>" || known.Contains(item)
                        || (item.StartsWith('[') && item.EndsWith(']') && screenIds.Contains(item[1..^1])))
                    {
                        resolved.Add(item);
                    }
                }

                var label = id.Length == 0 ? "" : lang.GetValueOrDefault($"screen.{id}") ?? id;
                screens.Add(new ShaderScreen(id, label, id.Length == 0 ? null : lang.GetValueOrDefault($"screen.{id}.comment"), resolved));
            }

            await Task.CompletedTask;
            return screens;
        }

        private async Task<List<ShaderProfile>> buildProfiles(Dictionary<string, string> properties, Dictionary<string, string> lang, List<ShaderOption> options)
        {
            var definitions = properties.Where(pair => pair.Key.StartsWith("profile.", StringComparison.Ordinal))
                .ToDictionary(pair => pair.Key["profile.".Length..], pair => pair.Value);
            var byName = options.ToDictionary(option => option.Name);
            var profiles = new List<ShaderProfile>();
            foreach (var id in definitions.Keys)
            {
                var values = new Dictionary<string, string>();
                await resolveProfile(id, definitions, byName, values, []);
                profiles.Add(new ShaderProfile(id, lang.GetValueOrDefault($"profile.{id}") ?? id, values));
            }

            return profiles;
        }

        private async Task resolveProfile(string id, Dictionary<string, string> definitions, Dictionary<string, ShaderOption> options, Dictionary<string, string> values, HashSet<string> visiting)
        {
            if (!definitions.TryGetValue(id, out var definition) || !visiting.Add(id))
            {
                return;
            }

            foreach (var token in definition.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.StartsWith("profile.", StringComparison.Ordinal))
                {
                    await resolveProfile(token["profile.".Length..], definitions, options, values, visiting);
                }
                else if (token.Contains('=') || token.Contains(':'))
                {
                    var parts = token.Split(['=', ':'], 2);
                    if (options.ContainsKey(parts[0]))
                    {
                        values[parts[0]] = parts[1];
                    }
                }
                else
                {
                    var name = token.TrimStart('!');
                    if (options.TryGetValue(name, out var option) && option.Toggle)
                    {
                        values[name] = token.StartsWith('!') ? "false" : "true";
                    }
                }
            }
        }

        private Task<Dictionary<string, string>> parseProperties(string text)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var lines = text.Replace("\r\n", "\n").Split('\n');
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index].TrimStart();
                while (line.EndsWith('\\') && index + 1 < lines.Length)
                {
                    line = line[..^1] + lines[++index].TrimStart();
                }

                if (line.Length == 0 || line[0] == '#' || line[0] == '!')
                {
                    continue;
                }

                var separator = line.IndexOfAny(['=', ':']);
                if (separator <= 0)
                {
                    continue;
                }

                result[line[..separator].Trim()] = line[(separator + 1)..].Trim();
            }

            return Task.FromResult(result);
        }

        private async Task<string> versionOf(string path)
        {
            if (!File.Exists(path))
            {
                return MissingVersion;
            }

            return Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path)))[..16].ToLowerInvariant();
        }
    }
}
