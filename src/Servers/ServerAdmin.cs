using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Servers;
using AxoClient.Servers.Contract;

namespace AxoClient.Servers
{
    // Verwaltung eines lokalen Servers: Spielerlisten, server.properties und Plugins bzw. Mods von Modrinth.
    public sealed partial class ServerAdmin : IServerAdmin
    {
        private const string Modrinth = "https://api.modrinth.com/v2";
        private const string MojangProfile = "https://api.mojang.com/users/profiles/minecraft/";
        private const int PageSize = 20;

        private readonly AppPaths _paths;
        private readonly ILocalServerManager _servers;
        private readonly IProcessRunner _processes;
        private readonly IApiClient _api;
        private readonly IDownloadManager _downloads;
        private readonly IPathGuard _pathGuard;
        private readonly ITextHelper _textHelper;
        private readonly IEventHub _events;
        private readonly SemaphoreSlim _lock = new(1, 1);

        private enum Kind { Text, Choice, Flag, Number }

        private sealed record Field(Kind Kind, string Default, string[]? Choices = null, int Min = 0, int Max = 0, int Length = 0);

        // Nur diese Eigenschaften lassen sich im Launcher ändern. Port und Spielerzahl kommen aus den Server-Einstellungen.
        private static readonly Dictionary<string, Field> _fields = new()
        {
            ["motd"] = new(Kind.Text, "", Length: 120),
            ["gamemode"] = new(Kind.Choice, "survival", ["survival", "creative", "adventure", "spectator"]),
            ["difficulty"] = new(Kind.Choice, "easy", ["peaceful", "easy", "normal", "hard"]),
            ["hardcore"] = new(Kind.Flag, "false"),
            ["pvp"] = new(Kind.Flag, "true"),
            ["allow-flight"] = new(Kind.Flag, "false"),
            ["allow-nether"] = new(Kind.Flag, "true"),
            ["enable-command-block"] = new(Kind.Flag, "false"),
            ["online-mode"] = new(Kind.Flag, "true"),
            ["view-distance"] = new(Kind.Number, "10", Min: 2, Max: 32),
            ["simulation-distance"] = new(Kind.Number, "10", Min: 2, Max: 32),
            ["spawn-protection"] = new(Kind.Number, "16", Min: 0, Max: 256),
            ["level-seed"] = new(Kind.Text, "", Length: 64)
        };

        public ServerAdmin(
            AppPaths paths,
            ILocalServerManager servers,
            IProcessRunner processes,
            IApiClient api,
            IDownloadManager downloads,
            IPathGuard pathGuard,
            ITextHelper textHelper,
            IEventHub events)
        {
            _paths = paths;
            _servers = servers;
            _processes = processes;
            _api = api;
            _downloads = downloads;
            _pathGuard = pathGuard;
            _textHelper = textHelper;
            _events = events;
        }

        private async Task<bool> isRunning(string id) => await _processes.Get(await _servers.ProcessKey(id)) != null;

        private async Task<LocalServer> requireGame(string id, CancellationToken cancellationToken)
        {
            var server = await _servers.Get(id, cancellationToken);
            if ((await _servers.Software(server.Software)).IsProxy)
            {
                throw new AxoException("localServers.admin.proxy");
            }
            return server;
        }

        // ---------- Spieler ----------

        public async Task<ServerPlayers> Players(string id, CancellationToken cancellationToken = default)
        {
            await requireGame(id, cancellationToken);
            var data = _paths.ServerData(id);
            var properties = await readProperties(id, cancellationToken);
            return new ServerPlayers(
                properties.GetValueOrDefault("white-list") == "true",
                properties.GetValueOrDefault("online-mode") != "false",
                await readList(Path.Combine(data, "whitelist.json"), cancellationToken),
                await readList(Path.Combine(data, "ops.json"), cancellationToken),
                await readList(Path.Combine(data, "banned-players.json"), cancellationToken));
        }

        private static async Task<IReadOnlyList<ServerPlayerEntry>> readList(string file, CancellationToken cancellationToken)
        {
            if (!File.Exists(file))
            {
                return [];
            }

            try
            {
                var array = JsonNode.Parse(await File.ReadAllTextAsync(file, cancellationToken)) as JsonArray ?? [];
                return array.OfType<JsonObject>()
                    .Select(entry => new ServerPlayerEntry(
                        entry["name"]?.GetValue<string>() ?? "?",
                        entry["uuid"]?.GetValue<string>(),
                        entry["reason"]?.GetValue<string>(),
                        entry["created"]?.GetValue<string>()))
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException)
            {
                return [];
            }
        }

        public async Task<ServerPlayers> PlayerAction(string id, string action, string? name, CancellationToken cancellationToken = default)
        {
            await requireGame(id, cancellationToken);
            var needsName = action is not ("whitelistOn" or "whitelistOff");
            if (needsName && (name == null || !playerName().IsMatch(name)))
            {
                throw new AxoException("localServers.players.invalidName");
            }

            if (await isRunning(id))
            {
                var command = action switch
                {
                    "whitelistOn" => "whitelist on",
                    "whitelistOff" => "whitelist off",
                    "whitelistAdd" => $"whitelist add {name}",
                    "whitelistRemove" => $"whitelist remove {name}",
                    "op" => $"op {name}",
                    "deop" => $"deop {name}",
                    "ban" => $"ban {name}",
                    "pardon" => $"pardon {name}",
                    "kick" => $"kick {name}",
                    _ => throw new AxoException("errors.invalidInput")
                };
                await _servers.SendCommand(id, command);
                // Der Server schreibt seine Listen selbst, kurz darauf sind sie aktuell.
                await Task.Delay(1200, cancellationToken);
                return await Players(id, cancellationToken);
            }

            await _lock.WaitAsync(cancellationToken);
            try
            {
                var data = _paths.ServerData(id);
                Directory.CreateDirectory(data);
                switch (action)
                {
                    case "whitelistOn":
                    case "whitelistOff":
                        var on = action == "whitelistOn" ? "true" : "false";
                        await writeProperties(id, new Dictionary<string, string> { ["white-list"] = on, ["enforce-whitelist"] = on }, cancellationToken);
                        break;
                    case "kick":
                        throw new AxoException("servers.notRunning");
                    case "whitelistAdd":
                        await addTo(id, Path.Combine(data, "whitelist.json"), name!, _ => { }, cancellationToken);
                        break;
                    case "op":
                        await addTo(id, Path.Combine(data, "ops.json"), name!, entry =>
                        {
                            entry["level"] = 4;
                            entry["bypassesPlayerLimit"] = false;
                        }, cancellationToken);
                        break;
                    case "ban":
                        await addTo(id, Path.Combine(data, "banned-players.json"), name!, entry =>
                        {
                            entry["created"] = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zz00", CultureInfo.InvariantCulture);
                            entry["source"] = "AxoClient";
                            entry["expires"] = "forever";
                            entry["reason"] = "Banned by an operator.";
                        }, cancellationToken);
                        break;
                    case "whitelistRemove":
                        await removeFrom(Path.Combine(data, "whitelist.json"), name!, cancellationToken);
                        break;
                    case "deop":
                        await removeFrom(Path.Combine(data, "ops.json"), name!, cancellationToken);
                        break;
                    case "pardon":
                        await removeFrom(Path.Combine(data, "banned-players.json"), name!, cancellationToken);
                        break;
                    default:
                        throw new AxoException("errors.invalidInput");
                }
            }
            finally
            {
                _lock.Release();
            }
            return await Players(id, cancellationToken);
        }

        private async Task addTo(string id, string file, string name, Action<JsonObject> fill, CancellationToken cancellationToken)
        {
            var array = await readArray(file, cancellationToken);
            if (array.OfType<JsonObject>().Any(entry => string.Equals(entry["name"]?.ToString(), name, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            var online = (await readProperties(id, cancellationToken)).GetValueOrDefault("online-mode") != "false";
            var (uuid, exactName) = online ? await lookUp(name, cancellationToken) : (offlineUuid(name), name);
            var entry = new JsonObject { ["uuid"] = uuid, ["name"] = exactName };
            fill(entry);
            array.Add(entry);
            await File.WriteAllTextAsync(file, array.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        }

        private static async Task removeFrom(string file, string name, CancellationToken cancellationToken)
        {
            var array = await readArray(file, cancellationToken);
            var keep = new JsonArray(array.OfType<JsonObject>()
                .Where(entry => !string.Equals(entry["name"]?.ToString(), name, StringComparison.OrdinalIgnoreCase))
                .Select(entry => (JsonNode)entry.DeepClone()).ToArray());
            await File.WriteAllTextAsync(file, keep.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        }

        private static async Task<JsonArray> readArray(string file, CancellationToken cancellationToken)
        {
            if (!File.Exists(file))
            {
                return [];
            }

            try
            {
                return JsonNode.Parse(await File.ReadAllTextAsync(file, cancellationToken)) as JsonArray ?? [];
            }
            catch (JsonException)
            {
                return [];
            }
        }

        private async Task<(string Uuid, string Name)> lookUp(string name, CancellationToken cancellationToken)
        {
            try
            {
                using var json = JsonDocument.Parse(await _api.GetString(MojangProfile + Uri.EscapeDataString(name), TimeSpan.FromHours(6), cancellationToken));
                var raw = json.RootElement.GetProperty("id").GetString() ?? "";
                var exact = json.RootElement.GetProperty("name").GetString() ?? name;
                if (raw.Length == 32)
                {
                    return ($"{raw[..8]}-{raw[8..12]}-{raw[12..16]}-{raw[16..20]}-{raw[20..]}", exact);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
            }
            throw new AxoException(new TextRef("localServers.players.unknown", ("name", name)));
        }

        // Gleiche UUID, die ein Server im Offline-Modus für einen Namen bildet (Version 3 aus "OfflinePlayer:<Name>").
        private static string offlineUuid(string name)
        {
            var hash = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
            hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
            hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
            var hex = Convert.ToHexStringLower(hash);
            return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
        }

        // ---------- server.properties ----------

        public async Task<IReadOnlyDictionary<string, string>> Properties(string id, CancellationToken cancellationToken = default)
        {
            var server = await requireGame(id, cancellationToken);
            var stored = await readProperties(id, cancellationToken);
            return _fields.ToDictionary(field => field.Key,
                field => stored.TryGetValue(field.Key, out var value) ? value : field.Key == "motd" ? server.Name : field.Value.Default);
        }

        public async Task<IReadOnlyDictionary<string, string>> SaveProperties(string id, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default)
        {
            await requireGame(id, cancellationToken);
            var clean = new Dictionary<string, string>();
            foreach (var (key, raw) in values)
            {
                if (!_fields.TryGetValue(key, out var field))
                {
                    continue;
                }

                clean[key] = field.Kind switch
                {
                    Kind.Text => (await _textHelper.Clean(raw, field.Length)).Replace("\n", " ").Replace("\r", ""),
                    Kind.Choice => field.Choices!.Contains(raw) ? raw : throw new AxoException("errors.invalidInput"),
                    Kind.Flag => raw is "true" or "false" ? raw : throw new AxoException("errors.invalidInput"),
                    Kind.Number => int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                        ? Math.Clamp(number, field.Min, field.Max).ToString(CultureInfo.InvariantCulture)
                        : throw new AxoException("errors.invalidInput"),
                    _ => throw new AxoException("errors.invalidInput")
                };
            }

            await _lock.WaitAsync(cancellationToken);
            try
            {
                Directory.CreateDirectory(_paths.ServerData(id));
                await writeProperties(id, clean, cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
            return await Properties(id, cancellationToken);
        }

        private async Task<Dictionary<string, string>> readProperties(string id, CancellationToken cancellationToken)
        {
            var file = Path.Combine(_paths.ServerData(id), "server.properties");
            var result = new Dictionary<string, string>();
            if (!File.Exists(file))
            {
                return result;
            }

            foreach (var line in await File.ReadAllLinesAsync(file, cancellationToken))
            {
                var trimmed = line.TrimStart();
                if (trimmed.Length == 0 || trimmed[0] is '#' or '!')
                {
                    continue;
                }

                var separator = trimmed.IndexOfAny(['=', ':']);
                if (separator > 0)
                {
                    result[unescape(trimmed[..separator].Trim())] = unescape(trimmed[(separator + 1)..].TrimStart());
                }
            }
            return result;
        }

        private async Task writeProperties(string id, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
        {
            var file = Path.Combine(_paths.ServerData(id), "server.properties");
            var lines = File.Exists(file) ? (await File.ReadAllLinesAsync(file, cancellationToken)).ToList() : [];
            foreach (var (key, value) in values)
            {
                var index = lines.FindIndex(line => line.TrimStart().StartsWith(key + "="));
                var text = $"{key}={escape(value)}";
                if (index >= 0)
                {
                    lines[index] = text;
                }
                else
                {
                    lines.Add(text);
                }
            }
            await File.WriteAllLinesAsync(file, lines, cancellationToken);
        }

        private static string unescape(string value)
        {
            if (!value.Contains('\\'))
            {
                return value;
            }

            var builder = new StringBuilder(value.Length);
            for (var i = 0; i < value.Length; i++)
            {
                if (value[i] != '\\' || i + 1 >= value.Length)
                {
                    builder.Append(value[i]);
                    continue;
                }

                var next = value[++i];
                if (next == 'u' && i + 4 < value.Length && int.TryParse(value.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                {
                    builder.Append((char)code);
                    i += 4;
                }
                else
                {
                    builder.Append(next switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => next });
                }
            }
            return builder.ToString();
        }

        // Nicht-ASCII als \uXXXX, damit auch ältere Server-Versionen den Text richtig lesen.
        private static string escape(string value)
        {
            var builder = new StringBuilder(value.Length);
            foreach (var character in value)
            {
                if (character == '\\')
                {
                    builder.Append("\\\\");
                }
                else if (character > 126 || character < 32)
                {
                    builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                }
                else
                {
                    builder.Append(character);
                }
            }
            return builder.ToString();
        }

        // ---------- Plugins und Mods ----------

        private sealed record AddonMeta(string ProjectId, string Title, string Version, string? IconUrl);

        private static (string Folder, string[] Loaders, bool Mods) addonTarget(ServerSoftware software) => software switch
        {
            ServerSoftware.Paper => ("plugins", ["paper", "spigot", "bukkit"], false),
            ServerSoftware.Velocity => ("plugins", ["velocity"], false),
            ServerSoftware.Fabric => ("mods", ["fabric"], true),
            _ => throw new AxoException("localServers.addons.unsupported")
        };

        private string metaFile(string id) => Path.Combine(_paths.Server(id), "addons.json");

        private async Task<Dictionary<string, AddonMeta>> readMeta(string id, CancellationToken cancellationToken)
        {
            var file = metaFile(id);
            if (!File.Exists(file))
            {
                return [];
            }

            try
            {
                return JsonSerializer.Deserialize<Dictionary<string, AddonMeta>>(await File.ReadAllTextAsync(file, cancellationToken)) ?? [];
            }
            catch (JsonException)
            {
                return [];
            }
        }

        private async Task writeMeta(string id, Dictionary<string, AddonMeta> meta, CancellationToken cancellationToken) =>
            await File.WriteAllTextAsync(metaFile(id), JsonSerializer.Serialize(meta), cancellationToken);

        private static string baseName(string file) => file.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase) ? file[..^".disabled".Length] : file;

        public async Task<IReadOnlyList<ServerAddon>> Addons(string id, CancellationToken cancellationToken = default)
        {
            var server = await _servers.Get(id, cancellationToken);
            var (folder, _, _) = addonTarget(server.Software);
            var directory = Path.Combine(_paths.ServerData(id), folder);
            if (!Directory.Exists(directory))
            {
                return [];
            }

            var meta = await readMeta(id, cancellationToken);
            return Directory.EnumerateFiles(directory)
                .Select(path => new FileInfo(path))
                .Where(info => info.Name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || info.Name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase))
                .Select(info =>
                {
                    var known = meta.GetValueOrDefault(baseName(info.Name));
                    return new ServerAddon(info.Name, known?.Title ?? Path.GetFileNameWithoutExtension(baseName(info.Name)),
                        !info.Name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase), info.Length, known?.ProjectId, known?.Version, known?.IconUrl);
                })
                .OrderBy(addon => addon.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public async Task<SearchPage> SearchAddons(string id, string text, SearchSort sort, IReadOnlyList<string> categories, int page, int pageSize,
            CancellationToken cancellationToken = default)
        {
            var server = await _servers.Get(id, cancellationToken);
            var (_, loaders, mods) = addonTarget(server.Software);
            var facets = new List<string[]> { loaders.Select(loader => $"categories:{loader}").ToArray() };
            if (mods)
            {
                facets.Add(["project_type:mod"]);
                facets.Add(["server_side:required", "server_side:optional"]);
            }
            if (server.Software != ServerSoftware.Velocity)
            {
                facets.Add([$"versions:{server.Version}"]);
            }
            foreach (var category in categories.Where(category => _textHelper.IsValidId(category)).Distinct().Take(20))
            {
                facets.Add([$"categories:{category}"]);
            }

            var query = await _textHelper.Clean(text, 100);
            var index = sort switch
            {
                SearchSort.Newest => "newest",
                SearchSort.Updated => "updated",
                SearchSort.Relevance when query.Length > 0 => "relevance",
                _ => "downloads"
            };
            var size = Math.Clamp(pageSize, 1, 100);
            var url = $"{Modrinth}/search?limit={size}&offset={Math.Clamp(page, 0, 500) * size}&index={index}" +
                      $"&query={Uri.EscapeDataString(query)}&facets={Uri.EscapeDataString(JsonSerializer.Serialize(facets))}";
            using var json = JsonDocument.Parse(await _api.GetString(url, TimeSpan.FromMinutes(10), cancellationToken));
            var items = new List<ContentProject>();
            foreach (var hit in json.RootElement.GetProperty("hits").EnumerateArray())
            {
                var slug = readString(hit, "slug") ?? "";
                var tags = strings(hit, "display_categories");
                if (tags.Count == 0)
                {
                    tags = strings(hit, "categories");
                }
                var gallery = readString(hit, "featured_gallery") ?? strings(hit, "gallery").FirstOrDefault();
                items.Add(new ContentProject("modrinth",
                    readString(hit, "project_id") ?? "",
                    slug,
                    await _textHelper.Clean(readString(hit, "title"), 100),
                    await _textHelper.Clean(readString(hit, "author"), 60),
                    await _textHelper.Clean(readString(hit, "description"), 400),
                    safeUrl(readString(hit, "icon_url")),
                    safeUrl(gallery),
                    hit.TryGetProperty("downloads", out var downloads) ? downloads.GetInt64() : 0,
                    tags.Where(tag => !_loaderTags.Contains(tag)).ToList(),
                    strings(hit, "categories").Where(_loaderTags.Contains).ToList(),
                    strings(hit, "versions"),
                    hit.TryGetProperty("date_modified", out var modified) && modified.ValueKind == JsonValueKind.String ? modified.GetDateTimeOffset() : null,
                    $"https://modrinth.com/{(mods ? "mod" : "plugin")}/{Uri.EscapeDataString(slug)}"));
            }
            return new SearchPage(items, json.RootElement.TryGetProperty("total_hits", out var total) ? total.GetInt32() : items.Count);
        }

        private static readonly HashSet<string> _loaderTags = ["fabric", "forge", "neoforge", "quilt", "bukkit", "paper", "spigot", "purpur", "folia", "velocity", "bungeecord", "waterfall", "sponge"];

        private static string? readString(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        private static List<string> strings(JsonElement element, string name) =>
            element.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array
                ? array.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!).ToList()
                : [];

        private static string? safeUrl(string? url) => url != null && url.StartsWith("https://", StringComparison.Ordinal) ? url : null;

        public async Task InstallAddon(string id, string projectId, string? versionId, JobContext job)
        {
            var server = await _servers.Get(id, job.Token);
            var target = addonTarget(server.Software);
            await _lock.WaitAsync(job.Token);
            try
            {
                var meta = await readMeta(id, job.Token);
                await install(server, target, projectId, versionId, meta, job, 0);
                await writeMeta(id, meta, job.Token);
            }
            finally
            {
                _lock.Release();
            }
            _events.Publish("servers.changed");
        }

        private async Task install(LocalServer server, (string Folder, string[] Loaders, bool Mods) target, string projectId, string? versionId,
            Dictionary<string, AddonMeta> meta, JobContext job, int depth)
        {
            if (!_textHelper.IsValidId(projectId) && !modrinthId().IsMatch(projectId))
            {
                throw new AxoException("errors.invalidInput");
            }

            using var project = JsonDocument.Parse(await _api.GetString($"{Modrinth}/project/{Uri.EscapeDataString(projectId)}", TimeSpan.FromMinutes(10), job.Token));
            var title = await _textHelper.Clean(project.RootElement.GetProperty("title").GetString(), 100);
            var realId = project.RootElement.GetProperty("id").GetString() ?? projectId;
            var icon = project.RootElement.TryGetProperty("icon_url", out var iconElement) && iconElement.GetString() is { } iconUrl && iconUrl.StartsWith("https://") ? iconUrl : null;
            await job.Status("localServers.addons.installing", ("name", title));

            var url = $"{Modrinth}/project/{Uri.EscapeDataString(realId)}/version?include_changelog=false&loaders={Uri.EscapeDataString(JsonSerializer.Serialize(target.Loaders))}";
            if (server.Software != ServerSoftware.Velocity)
            {
                url += $"&game_versions={Uri.EscapeDataString(JsonSerializer.Serialize(new[] { server.Version }))}";
            }

            using var versions = JsonDocument.Parse(await _api.GetString(url, null, job.Token));
            var all = versions.RootElement.EnumerateArray().ToList();
            var version = versionId != null
                ? all.FirstOrDefault(element => element.GetProperty("id").GetString() == versionId)
                : all.FirstOrDefault(element => element.GetProperty("version_type").GetString() == "release");
            if (version.ValueKind == JsonValueKind.Undefined && versionId == null)
            {
                version = all.FirstOrDefault();
            }
            if (version.ValueKind == JsonValueKind.Undefined)
            {
                throw new AxoException(new TextRef("localServers.addons.noVersion", ("name", title), ("version", server.Version)));
            }

            var files = version.GetProperty("files").EnumerateArray().ToList();
            var file = files.FirstOrDefault(element => element.TryGetProperty("primary", out var primary) && primary.GetBoolean());
            if (file.ValueKind == JsonValueKind.Undefined)
            {
                file = files.FirstOrDefault();
            }
            if (file.ValueKind == JsonValueKind.Undefined)
            {
                throw new AxoException(new TextRef("localServers.addons.noVersion", ("name", title), ("version", server.Version)));
            }

            var directory = Path.Combine(_paths.ServerData(server.Id), target.Folder);
            Directory.CreateDirectory(directory);
            var fileName = Path.GetFileName(file.GetProperty("filename").GetString() ?? "");
            var path = fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) ? _pathGuard.SafeCombine(directory, fileName) : null;
            if (path == null)
            {
                throw new AxoException("errors.invalidInput");
            }

            foreach (var old in meta.Where(entry => entry.Value.ProjectId == realId).Select(entry => entry.Key).ToList())
            {
                foreach (var candidate in new[] { old, old + ".disabled" })
                {
                    var oldPath = _pathGuard.SafeCombine(directory, candidate);
                    if (oldPath != null && File.Exists(oldPath) && !string.Equals(oldPath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(oldPath);
                    }
                }
                meta.Remove(old);
            }

            var hashes = file.GetProperty("hashes");
            await _downloads.Download(new DownloadRequest(
                file.GetProperty("url").GetString()!, path,
                hashes.TryGetProperty("sha1", out var sha1) ? sha1.GetString() : null,
                hashes.TryGetProperty("sha512", out var sha512) ? sha512.GetString() : null,
                file.TryGetProperty("size", out var size) ? size.GetInt64() : null), null, job.Token);
            meta[fileName] = new AddonMeta(realId, title, version.GetProperty("version_number").GetString() ?? "", icon);

            if (depth >= 3 || !version.TryGetProperty("dependencies", out var dependencies))
            {
                return;
            }

            foreach (var dependency in dependencies.EnumerateArray())
            {
                if (dependency.GetProperty("dependency_type").GetString() != "required"
                    || !dependency.TryGetProperty("project_id", out var dependencyId) || dependencyId.GetString() is not { Length: > 0 } dependencyProject
                    || meta.Values.Any(known => known.ProjectId == dependencyProject))
                {
                    continue;
                }

                await install(server, target, dependencyProject, null, meta, job, depth + 1);
            }
        }

        private async Task<string> addonPath(string id, string file, CancellationToken cancellationToken)
        {
            var server = await _servers.Get(id, cancellationToken);
            var (folder, _, _) = addonTarget(server.Software);
            var name = Path.GetFileName(file);
            var path = name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)
                ? _pathGuard.SafeCombine(Path.Combine(_paths.ServerData(id), folder), name)
                : null;
            return path != null && File.Exists(path) ? path : throw new AxoException("localServers.addons.notFound");
        }

        public async Task SetAddonEnabled(string id, string file, bool enabled, CancellationToken cancellationToken = default)
        {
            var path = await addonPath(id, file, cancellationToken);
            var isEnabled = !path.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
            if (isEnabled != enabled)
            {
                File.Move(path, enabled ? baseName(path) : path + ".disabled", overwrite: true);
            }
            _events.Publish("servers.changed");
        }

        public async Task RemoveAddon(string id, string file, CancellationToken cancellationToken = default)
        {
            var path = await addonPath(id, file, cancellationToken);
            await Task.Run(() => Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin), cancellationToken);
            await _lock.WaitAsync(cancellationToken);
            try
            {
                var meta = await readMeta(id, cancellationToken);
                if (meta.Remove(baseName(Path.GetFileName(path))))
                {
                    await writeMeta(id, meta, cancellationToken);
                }
            }
            finally
            {
                _lock.Release();
            }
            _events.Publish("servers.changed");
        }

        [GeneratedRegex("^[A-Za-z0-9_]{3,16}$")]
        private static partial Regex playerName();

        [GeneratedRegex("^[A-Za-z0-9]{8}$")]
        private static partial Regex modrinthId();
    }
}
