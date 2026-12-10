using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;

namespace AxoClient.Content
{
    public class ModMetadataReader : IModMetadataReader
    {
        private const long MaxMetaBytes = 1024 * 1024;
        private readonly MiniToml _miniToml = new();

        private readonly HashSet<string> _ignoredDependencies = new(StringComparer.OrdinalIgnoreCase)
        {
            "minecraft", "java", "fabricloader", "fabric-loader", "quilt_loader", "forge", "neoforge", "fml", "javafml",
            "mixinextras"
        };

        public async Task<ModMetadataResult?> Read(string jarPath, string? preferLoader = null)
        {
            try
            {
                using var zip = ZipFile.OpenRead(jarPath);
                return await Read(zip, preferLoader);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException or JsonException)
            {
                return null;
            }
        }

        public async Task<ModMetadataResult?> Read(ZipArchive zip, string? preferLoader = null)
        {
            var variants = new List<(string Loader, Func<ModMetadataResult?> Parse)>();
            if (await entry(zip, "fabric.mod.json") is { } fabric)
            {
                variants.Add(("fabric", () => readFabric(fabric)));
            }

            if (await entry(zip, "quilt.mod.json") is { } quilt)
            {
                variants.Add(("quilt", () => readQuilt(quilt)));
            }

            if (await entry(zip, "META-INF/neoforge.mods.toml") is { } neoForge)
            {
                variants.Add(("neoforge", () => readToml(neoForge, "neoforge")));
            }

            if (await entry(zip, "META-INF/mods.toml") is { } forge)
            {
                variants.Add(("forge", () => readToml(forge, "forge")));
            }

            if (variants.Count == 0 && await entry(zip, "mcmod.info") is { } legacy)
            {
                variants.Add(("forge", () => readMcmodInfo(legacy)));
            }

            string[] wanted = preferLoader switch
            {
                "quilt" => ["quilt", "fabric"],
                "forge" => ["forge", "neoforge"],
                "neoforge" => ["neoforge", "forge"],
                null => [],
                _ => [preferLoader]
            };
            var chosen = wanted.Select(wantedLoader => variants.FirstOrDefault(variant => variant.Loader == wantedLoader)).FirstOrDefault(variant => variant.Parse != null);
            if (chosen.Parse == null && variants.Count > 0)
            {
                chosen = variants[0];
            }

            var result = chosen.Parse?.Invoke();
            if (result != null)
            {
                result.Meta.Loaders = result.Meta.Loaders.Concat(variants.Select(variant => variant.Loader)).Concat(await serviceLoaders(zip)).Distinct().ToList();
            }

            var (nestedIds, libraries) = await readNested(zip, 0);
            if (result == null)
            {
                var nestedOnly = nestedIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (nestedOnly.Count == 0)
                {
                    return null;
                }

                var container = new ModMetadata { Format = ModMetadata.CurrentFormat, Provides = nestedOnly, Libraries = libraries };
                container.Packages = await packages(zip);
                return new ModMetadataResult(container, null, null, null);
            }
            result.Meta.Format = ModMetadata.CurrentFormat;
            result.Meta.ModVersion = result.Version;
            result.Meta.Packages = await packages(zip);
            result.Meta.Provides.AddRange(nestedIds);
            result.Meta.Libraries = libraries;
            if (result.Meta.Mixins.Count == 0)
            {
                result.Meta.Mixins = zip.Entries.Where(zipEntry => !zipEntry.FullName.Contains('/') && zipEntry.Name.EndsWith(".mixins.json"))
                    .Select(zipEntry => zipEntry.Name).Take(20).ToList();
            }

            return result;
        }

        private async Task<IEnumerable<string>> serviceLoaders(ZipArchive zip)
        {
            return await iterate();
            Task<IEnumerable<string>> iterate()
            {
                return Task.FromResult(iterate1());
                IEnumerable<string> iterate1()
                {
                    const string services = "META-INF/services/";
                    foreach (var entry in zip.Entries.Where(zipEntry => zipEntry.FullName.StartsWith(services, StringComparison.Ordinal)))
                    {
                        var name = entry.FullName[services.Length..];
                        if (name.StartsWith("net.minecraftforge.", StringComparison.Ordinal))
                        {
                            yield return "forge";
                        }
                        else if (name.StartsWith("net.neoforged.", StringComparison.Ordinal))
                        {
                            yield return "neoforge";
                        }
                    }
                }
            }
        }

        private async Task<string?> entry(ZipArchive zip, string name)
        {
            var entry = zip.GetEntry(name);
            if (entry == null || entry.Length > MaxMetaBytes)
            {
                return null;
            }

            using var reader = new StreamReader(entry.Open());
            return await reader.ReadToEndAsync();
        }

        private ModMetadataResult readFabric(string json)
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = document.RootElement;
            var meta = new ModMetadata
            {
                ModId = readString(root, "id"),
                Loaders = ["fabric"],
                Depends = keys(root, "depends"),
                Breaks = keys(root, "breaks"),
                Conflicts = keys(root, "conflicts"),
                Provides = root.TryGetProperty("provides", out var provides) && provides.ValueKind == JsonValueKind.Array
                    ? provides.EnumerateArray().Select(providedMod => providedMod.GetString()).OfType<string>().ToList()
                    : []
            };
            if (root.TryGetProperty("depends", out var depends) && depends.ValueKind == JsonValueKind.Object)
            {
                meta.MinecraftRange = rangeText(depends, "minecraft");
                meta.LoaderRange = rangeText(depends, "fabricloader");
            }
            meta.BreakRanges = ranges(root, "breaks");
            meta.ConflictRanges = ranges(root, "conflicts");
            if (root.TryGetProperty("mixins", out var mixins) && mixins.ValueKind == JsonValueKind.Array)
            {
                meta.Mixins = mixins.EnumerateArray()
                    .Select(mixin => mixin.ValueKind == JsonValueKind.String ? mixin.GetString() : readString(mixin, "config"))
                    .OfType<string>().Take(20).ToList();
            }

            var author = root.TryGetProperty("authors", out var authors) && authors.ValueKind == JsonValueKind.Array && authors.GetArrayLength() > 0
                ? authors[0].ValueKind == JsonValueKind.String ? authors[0].GetString() : readString(authors[0], "name")
                : null;
            return new ModMetadataResult(meta, readString(root, "name"), readString(root, "version"), author);
        }

        private ModMetadataResult readQuilt(string json)
        {
            using var document = JsonDocument.Parse(json);
            var loader = document.RootElement.TryGetProperty("quilt_loader", out var quiltLoader) ? quiltLoader : default;
            var meta = new ModMetadata { ModId = loader.ValueKind == JsonValueKind.Object ? readString(loader, "id") : null, Loaders = ["quilt"] };
            if (loader.ValueKind == JsonValueKind.Object && loader.TryGetProperty("depends", out var dependencies) && dependencies.ValueKind == JsonValueKind.Array)
            {
                foreach (var dependency in dependencies.EnumerateArray())
                {
                    var id = dependency.ValueKind == JsonValueKind.String ? dependency.GetString() : readString(dependency, "id");
                    var optional = dependency.ValueKind == JsonValueKind.Object && dependency.TryGetProperty("optional", out var optionalElement) && optionalElement.GetBoolean();
                    if (id == "minecraft")
                    {
                        meta.MinecraftRange = dependency.ValueKind == JsonValueKind.Object ? readString(dependency, "versions") : null;
                    }
                    else if (id != null && !optional && !_ignoredDependencies.Contains(id))
                    {
                        meta.Depends.Add(id);
                    }
                }
            }
            var metadata = loader.ValueKind == JsonValueKind.Object && loader.TryGetProperty("metadata", out var metadataElement) ? metadataElement : default;
            return new ModMetadataResult(meta, metadata.ValueKind == JsonValueKind.Object ? readString(metadata, "name") : null,
                loader.ValueKind == JsonValueKind.Object ? readString(loader, "version") : null, null);
        }

        private ModMetadataResult readToml(string toml, string loaderName)
        {
            var tables = _miniToml.Parse(toml);
            var mod = tables.FirstOrDefault(table => table.Name == "mods");
            var modId = mod?.Get("modId");
            var meta = new ModMetadata { ModId = modId, Loaders = [loaderName] };
            var ownIds = tables.Where(table => table.Name == "mods").Select(table => table.Get("modId")).OfType<string>()
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            meta.Provides.AddRange(ownIds.Where(id => !string.Equals(id, modId, StringComparison.OrdinalIgnoreCase)));
            foreach (var dependency in tables.Where(table => table.Name.StartsWith("dependencies.", StringComparison.Ordinal)))
            {
                var id = dependency.Get("modId");
                if (id == null || ownIds.Contains(id))
                {
                    continue;
                }
                if (string.Equals(dependency.Get("side"), "SERVER", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var type = dependency.Get("type")?.ToLowerInvariant();
                var mandatory = dependency.Get("mandatory") == "true" || type == "required";
                var primary = modId != null && dependency.Name.Equals($"dependencies.{modId}", StringComparison.OrdinalIgnoreCase);
                if (id == "minecraft")
                {
                    if (primary || meta.MinecraftRange == null)
                    {
                        meta.MinecraftRange = dependency.Get("versionRange");
                    }
                }
                else if (id is "forge" or "neoforge")
                {
                    if (primary || meta.LoaderRange == null)
                    {
                        meta.LoaderRange = dependency.Get("versionRange");
                    }
                }
                else if (type == "incompatible")
                {
                    meta.Breaks.Add(id);
                    if (dependency.Get("versionRange") is { Length: > 0 } range)
                    {
                        meta.BreakRanges[id] = range;
                    }
                }
                else if (type == "discouraged")
                {
                    meta.Conflicts.Add(id);
                    if (dependency.Get("versionRange") is { Length: > 0 } range)
                    {
                        meta.ConflictRanges[id] = range;
                    }
                }
                else if (mandatory && !_ignoredDependencies.Contains(id))
                {
                    meta.Depends.Add(id);
                }
            }
            meta.Mixins = tables.Where(table => table.Name == "mixins").Select(table => table.Get("config")).OfType<string>().ToList();
            return new ModMetadataResult(meta, mod?.Get("displayName"), mod?.Get("version") is { } modVersion && !modVersion.Contains("${") ? modVersion : null, mod?.Get("authors"));
        }

        private ModMetadataResult? readMcmodInfo(string json)
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true });
            var root = document.RootElement;
            var first = root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0 ? root[0]
                : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("modList", out var list) && list.GetArrayLength() > 0 ? list[0]
                : default;
            if (first.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return new ModMetadataResult(new ModMetadata
            {
                ModId = readString(first, "modid"),
                Loaders = ["forge"],
                MinecraftRange = readString(first, "mcversion")
            }, readString(first, "name"), readString(first, "version"), null);
        }

        private async Task<(List<string> Ids, Dictionary<string, List<string>> Libraries)> readNested(ZipArchive zip, int depth)
        {
            var ids = new List<string>();
            var libraries = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var moduleJars = await forgeNestedPaths(zip);
            foreach (var entry in zip.Entries.Where(zipEntry => (zipEntry.FullName.StartsWith("META-INF/jars/") || zipEntry.FullName.StartsWith("META-INF/jarjar/"))
                                                         && zipEntry.Name.EndsWith(".jar") && zipEntry.Length < 32 * 1024 * 1024).Take(200))
            {
                try
                {
                    using var buffer = new MemoryStream();
                    using (var stream = entry.Open())
                    {
                        await stream.CopyToAsync(buffer);
                    }

                    buffer.Position = 0;
                    using var nested = new ZipArchive(buffer, ZipArchiveMode.Read);
                    var loadedByForge = moduleJars.Contains(entry.FullName);
                    var ownPackages = loadedByForge ? await fullPackages(nested) : [];
                    if (ownPackages.Count > 0)
                    {
                        libraries.TryAdd(await libraryName(entry.Name), ownPackages);
                    }

                    var inner = await Read(nested);
                    if (inner is { Meta.ModId: { } id })
                    {
                        ids.Add(id);
                        ids.AddRange(inner.Meta.Provides);
                    }

                    var deeper = !loadedByForge ? []
                        : inner?.Meta.Libraries ?? (depth < 3 ? (await readNested(nested, depth + 1)).Libraries : []);
                    foreach (var (name, packages) in deeper)
                    {
                        libraries.TryAdd(name, packages);
                    }
                }
                catch (Exception exception) when (exception is InvalidDataException or IOException or JsonException)
                {
                }
            }
            return (ids, libraries);
        }

        private async Task<HashSet<string>> forgeNestedPaths(ZipArchive zip)
        {
            var paths = zip.Entries.Where(zipEntry => zipEntry.FullName.StartsWith("META-INF/jarjar/") && zipEntry.Name.EndsWith(".jar"))
                .Select(zipEntry => zipEntry.FullName).ToHashSet(StringComparer.Ordinal);
            if (await entry(zip, "META-INF/jarjar/metadata.json") is not { } metadata)
            {
                return paths;
            }

            try
            {
                using var document = JsonDocument.Parse(metadata);
                if (document.RootElement.TryGetProperty("jars", out var jars) && jars.ValueKind == JsonValueKind.Array)
                {
                    foreach (var jar in jars.EnumerateArray())
                    {
                        if (readString(jar, "path") is { } path)
                        {
                            paths.Add(path);
                        }
                    }
                }
            }
            catch (JsonException)
            {
            }
            return paths;
        }

        private Task<string> libraryName(string fileName)
        {
            var name = Path.GetFileNameWithoutExtension(fileName);
            var versionStart = Regex.Match(name, @"-\d");
            return Task.FromResult((versionStart.Success ? name[..versionStart.Index] : name).ToLowerInvariant());
        }

        private Task<List<string>> fullPackages(ZipArchive zip) =>
            Task.FromResult(zip.Entries.Where(zipEntry => zipEntry.FullName.EndsWith(".class", StringComparison.Ordinal) && !zipEntry.FullName.StartsWith("META-INF/")
                                          && zipEntry.FullName.Contains('/'))
                .Select(zipEntry => zipEntry.FullName[..zipEntry.FullName.LastIndexOf('/')].Replace('/', '.'))
                .Distinct()
                .Take(80)
                .ToList());

        private Task<List<string>> packages(ZipArchive zip) =>
            Task.FromResult(zip.Entries.Where(zipEntry => zipEntry.FullName.EndsWith(".class", StringComparison.Ordinal) && !zipEntry.FullName.StartsWith("META-INF/"))
                .Select(zipEntry => zipEntry.FullName.Split('/'))
                .Where(parts => parts.Length > 2)
                .Select(parts => string.Join('.', parts.Take(Math.Min(3, parts.Length - 1))))
                .Distinct()
                .Take(30)
                .ToList());

        private string? readString(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var valueElement) && valueElement.ValueKind == JsonValueKind.String ? valueElement.GetString() : null;

        private List<string> keys(JsonElement root, string name) =>
            root.TryGetProperty(name, out var jsonObject) && jsonObject.ValueKind == JsonValueKind.Object
                ? jsonObject.EnumerateObject().Select(property => property.Name).Where(dependencyName => !_ignoredDependencies.Contains(dependencyName)).ToList()
                : [];

        private Dictionary<string, string> ranges(JsonElement root, string name) =>
            root.TryGetProperty(name, out var jsonObject) && jsonObject.ValueKind == JsonValueKind.Object
                ? jsonObject.EnumerateObject().Select(property => (property.Name, Range: rangeText(jsonObject, property.Name)))
                    .Where(pair => pair.Range is { Length: > 0 })
                    .ToDictionary(pair => pair.Name, pair => pair.Range!, StringComparer.OrdinalIgnoreCase)
                : [];

        private string? rangeText(JsonElement depends, string key) =>
            depends.TryGetProperty(key, out var rangeElement)
                ? rangeElement.ValueKind == JsonValueKind.String ? rangeElement.GetString()
                : rangeElement.ValueKind == JsonValueKind.Array ? string.Join(" || ", rangeElement.EnumerateArray().Where(rangePart => rangePart.ValueKind == JsonValueKind.String).Select(rangePart => rangePart.GetString()))
                : null
                : null;

        public class MiniToml
        {
            public sealed class Table
            {
                public Table(string name)
                {
                    Name = name;
                }

                public string Name { get; }
                public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
                public string? Get(string key) => Values.GetValueOrDefault(key);
            }

            public List<Table> Parse(string text)
            {
                var tables = new List<Table>();
                var current = new Table("");
                tables.Add(current);
                string? multiKey = null;
                var multi = new System.Text.StringBuilder();
                foreach (var rawLine in text.Split('\n'))
                {
                    var line = rawLine.TrimEnd('\r');
                    if (multiKey != null)
                    {
                        var end = line.IndexOf("'''", StringComparison.Ordinal);
                        if (end < 0)
                        {
                            end = line.IndexOf("\"\"\"", StringComparison.Ordinal);
                        }

                        if (end >= 0)
                        {
                            multi.Append(line[..end]);
                            current.Values[multiKey] = multi.ToString();
                            multiKey = null;
                        }
                        else
                        {
                            multi.AppendLine(line);
                        }

                        continue;
                    }
                    var trimmed = stripComment(line).Trim();
                    if (trimmed.Length == 0)
                    {
                        continue;
                    }

                    if (trimmed.StartsWith("[[") && trimmed.EndsWith("]]"))
                    {
                        current = new Table(trimmed[2..^2].Trim());
                        tables.Add(current);
                        continue;
                    }
                    if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
                    {
                        current = new Table(trimmed[1..^1].Trim());
                        tables.Add(current);
                        continue;
                    }
                    var equalsIndex = trimmed.IndexOf('=');
                    if (equalsIndex <= 0)
                    {
                        continue;
                    }

                    var key = trimmed[..equalsIndex].Trim().Trim('"');
                    var value = trimmed[(equalsIndex + 1)..].Trim();
                    if (value.StartsWith("'''") || value.StartsWith("\"\"\""))
                    {
                        var rest = value[3..];
                        var close = rest.IndexOf(value[..3], StringComparison.Ordinal);
                        if (close >= 0)
                        {
                            current.Values[key] = rest[..close];
                        }
                        else
                        {
                            multiKey = key;
                            multi.Clear().AppendLine(rest);
                        }
                        continue;
                    }
                    current.Values[key] = unquote(value);
                }
                return tables;
            }

            private string stripComment(string line)
            {
                var inString = false;
                var quote = '\0';
                for (var index = 0; index < line.Length; index++)
                {
                    var character = line[index];
                    if (inString)
                    {
                        if (character == quote)
                        {
                            inString = false;
                        }
                    }
                    else if (character is '"' or '\'')
                    {
                        inString = true;
                        quote = character;
                    }
                    else if (character == '#')
                    {
                        return line[..index];
                    }
                }
                return line;
            }

            private string unquote(string value) =>
                value.Length >= 2 && (value[0] == '"' && value[^1] == '"' || value[0] == '\'' && value[^1] == '\'')
                    ? value[1..^1]
                    : value;
        }
    }
}
