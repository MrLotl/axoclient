using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.Content.Contract;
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
        private readonly IApiClient _api;
        private readonly IDownloadManager _downloads;
        private readonly IPathGuard _pathGuard;
        private readonly ITextHelper _textHelper;
        private readonly IEventHub _events;
        private readonly IConfigFileStore _configFiles;
        private readonly SemaphoreSlim _lock = new(1, 1);

        // Diese Werte stehen vor dem ersten Start in der server.properties, den Rest ergänzt Minecraft. Port und Spielerzahl kommen aus AxoClient.
        private static readonly Dictionary<string, string> _defaults = new()
        {
            ["motd"] = "",
            ["gamemode"] = "survival",
            ["difficulty"] = "easy",
            ["hardcore"] = "false",
            ["pvp"] = "true",
            ["allow-flight"] = "false",
            ["allow-nether"] = "true",
            ["enable-command-block"] = "false",
            ["online-mode"] = "true",
            ["white-list"] = "false",
            ["view-distance"] = "10",
            ["simulation-distance"] = "10",
            ["spawn-protection"] = "16",
            ["level-seed"] = ""
        };

        public ServerAdmin(
            AppPaths paths,
            ILocalServerManager servers,
            IApiClient api,
            IDownloadManager downloads,
            IPathGuard pathGuard,
            ITextHelper textHelper,
            IEventHub events,
            IConfigFileStore configFiles)
        {
            _paths = paths;
            _servers = servers;
            _api = api;
            _downloads = downloads;
            _pathGuard = pathGuard;
            _textHelper = textHelper;
            _events = events;
            _configFiles = configFiles;
        }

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

            if (await _servers.IsRunning(id))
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

        public async Task AddToWhitelist(string id, IReadOnlyList<string> names, CancellationToken cancellationToken = default)
        {
            if (names.Any(name => !playerName().IsMatch(name)))
            {
                throw new AxoException("localServers.players.invalidName");
            }

            var listed = (await Players(id, cancellationToken)).Whitelist.Select(entry => entry.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = names.Where(name => !listed.Contains(name)).ToList();
            if (missing.Count > 0 && await _servers.IsRunning(id))
            {
                foreach (var name in missing)
                {
                    await _servers.SendCommand(id, $"whitelist add {name}");
                }
                await Task.Delay(1200, cancellationToken);
                return;
            }

            foreach (var name in missing)
            {
                await PlayerAction(id, "whitelistAdd", name, cancellationToken);
            }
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

        private ConfigFile propertiesFile(string id) => new("server.properties", "properties",
            Path.Combine(_paths.ServerData(id), "server.properties"), Path.Combine(_paths.Server(id), "config-backups", "server.properties"));

        public async Task<ModConfigDocument> ReadPropertiesFile(string id, CancellationToken cancellationToken = default)
        {
            var server = await requireGame(id, cancellationToken);
            await _lock.WaitAsync(cancellationToken);
            try
            {
                // Port und Spielerzahl gibt AxoClient vor. Vor dem ersten Start gibt es noch keine Datei, dann stehen dort die Standardwerte.
                var stored = await readProperties(id, cancellationToken);
                var wanted = stored.Count > 0 ? [] : new Dictionary<string, string>(_defaults) { ["motd"] = server.Name };
                wanted["server-port"] = server.Port.ToString(CultureInfo.InvariantCulture);
                wanted["max-players"] = server.MaxPlayers.ToString(CultureInfo.InvariantCulture);
                var missing = wanted.Where(pair => stored.GetValueOrDefault(pair.Key) != pair.Value).ToDictionary();
                if (missing.Count > 0)
                {
                    Directory.CreateDirectory(_paths.ServerData(id));
                    await writeProperties(id, missing, cancellationToken);
                }
                return await _configFiles.Read(propertiesFile(id));
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<ModConfigDocument> SavePropertiesFile(string id, string text, string version, CancellationToken cancellationToken = default)
        {
            var server = await requireGame(id, cancellationToken);
            var lines = text.Split('\n');
            for (var index = 0; index < lines.Length; index++)
            {
                if (lines[index].TrimStart() is { Length: > 0 } line && line[0] is not ('#' or '!'))
                {
                    lines[index] = escapeUnicode(lines[index]);
                }
            }

            var values = parseProperties(lines);
            var port = number(values, "server-port", server.Port);
            if (port is null or < 1024 or > 65535)
            {
                throw new AxoException("servers.portInvalid");
            }

            var maxPlayers = number(values, "max-players", server.MaxPlayers);
            if (maxPlayers is null or < 1 or > 500)
            {
                throw new AxoException("servers.maxPlayersInvalid");
            }

            await _lock.WaitAsync(cancellationToken);
            try
            {
                var saved = await _configFiles.Save(propertiesFile(id), string.Join('\n', lines), version);
                await takeOver(server, port.Value, maxPlayers.Value, cancellationToken);
                return saved;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<IReadOnlyList<ModConfigBackup>> PropertiesBackups(string id, CancellationToken cancellationToken = default)
        {
            await requireGame(id, cancellationToken);
            return await _configFiles.Backups(propertiesFile(id));
        }

        public async Task<ModConfigDocument> RestorePropertiesFile(string id, string backupId, CancellationToken cancellationToken = default)
        {
            var server = await requireGame(id, cancellationToken);
            await _lock.WaitAsync(cancellationToken);
            try
            {
                var restored = await _configFiles.Restore(propertiesFile(id), backupId);
                var values = parseProperties(restored.Text.Split('\n'));
                await takeOver(server,
                    number(values, "server-port", server.Port) is { } port and >= 1024 and <= 65535 ? port : server.Port,
                    number(values, "max-players", server.MaxPlayers) is { } players and >= 1 and <= 500 ? players : server.MaxPlayers, cancellationToken);
                return restored;
            }
            finally
            {
                _lock.Release();
            }
        }

        private static int? number(Dictionary<string, string> values, string key, int fallback) =>
            !values.TryGetValue(key, out var raw) ? fallback
            : int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

        // Port und Spielerzahl aus der Datei gelten auch für AxoClient, sonst überschriebe der nächste Start sie wieder.
        private async Task takeOver(LocalServer server, int port, int maxPlayers, CancellationToken cancellationToken)
        {
            if (server.Port != port || server.MaxPlayers != maxPlayers)
            {
                await _servers.Update(server.Id, new ServerRequest(server.Name, server.Software, server.Version, port, maxPlayers, server.MemoryMb,
                    server.OpenToInternet, server.EulaAccepted), cancellationToken);
            }
        }

        private async Task<Dictionary<string, string>> readProperties(string id, CancellationToken cancellationToken)
        {
            var file = Path.Combine(_paths.ServerData(id), "server.properties");
            return File.Exists(file) ? parseProperties(await File.ReadAllLinesAsync(file, cancellationToken)) : [];
        }

        private static Dictionary<string, string> parseProperties(IEnumerable<string> lines)
        {
            var result = new Dictionary<string, string>();
            foreach (var line in lines.Select(entry => entry.TrimEnd('\r')))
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
        private static string escape(string value) => escapeUnicode(value.Replace("\\", "\\\\"));

        private static string escapeUnicode(string value)
        {
            var builder = new StringBuilder(value.Length);
            foreach (var character in value)
            {
                if (character > 126 || (character < 32 && character is not ('\t' or '\r')))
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

        private static IEnumerable<FileInfo> jarsIn(string directory) => new DirectoryInfo(directory).EnumerateFiles()
            .Where(info => info.Name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || info.Name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase));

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
            return jarsIn(directory)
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

        // ---------- Updates ----------

        // Erkennt Dateien an ihrem Hash, deshalb finden sich auch Updates für Plugins, die von Hand in den Ordner gelegt wurden.
        public async Task<IReadOnlyList<ServerAddonUpdate>> AddonUpdates(string id, CancellationToken cancellationToken = default)
        {
            var server = await _servers.Get(id, cancellationToken);
            var target = addonTarget(server.Software);
            var directory = Path.Combine(_paths.ServerData(id), target.Folder);
            var fileByHash = new Dictionary<string, string>();
            if (Directory.Exists(directory))
            {
                foreach (var jar in jarsIn(directory))
                {
                    try
                    {
                        await using var stream = new FileStream(jar.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        fileByHash[await _textHelper.Sha1Hex(stream)] = jar.Name;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }

            if (fileByHash.Count == 0)
            {
                return [];
            }

            var hashes = fileByHash.Keys.ToList();
            var installed = await _api.PostJson<Dictionary<string, JsonElement>>($"{Modrinth}/version_files", new { hashes, algorithm = "sha1" }, cancellationToken) ?? [];
            await remember(id, installed, fileByHash, cancellationToken);

            // Wer eine Vorabversion nutzt, bekommt auch Vorabversionen angeboten, alle anderen nur fertige.
            var latest = new Dictionary<string, JsonElement>();
            foreach (var group in installed.GroupBy(entry => readString(entry.Value, "version_type") == "release"))
            {
                var body = new Dictionary<string, object> { ["hashes"] = group.Select(entry => entry.Key).ToList(), ["algorithm"] = "sha1", ["loaders"] = target.Loaders };
                if (server.Software != ServerSoftware.Velocity)
                {
                    body["game_versions"] = new[] { server.Version };
                }
                if (group.Key)
                {
                    body["version_types"] = new[] { "release" };
                }

                foreach (var (hash, version) in await _api.PostJson<Dictionary<string, JsonElement>>($"{Modrinth}/version_files/update", body, cancellationToken) ?? [])
                {
                    latest[hash] = version;
                }
            }

            var meta = await readMeta(id, cancellationToken);
            return installed
                .Where(entry => fileByHash.ContainsKey(entry.Key) && latest.TryGetValue(entry.Key, out var version)
                    && readString(version, "id") != readString(entry.Value, "id")
                    && version.GetProperty("date_published").GetDateTimeOffset() > entry.Value.GetProperty("date_published").GetDateTimeOffset())
                .Select(entry =>
                {
                    var file = fileByHash[entry.Key];
                    var known = meta.GetValueOrDefault(baseName(file));
                    return new ServerAddonUpdate(file, known?.Title ?? Path.GetFileNameWithoutExtension(baseName(file)), readString(entry.Value, "version_number") ?? "",
                        readString(latest[entry.Key], "version_number") ?? "", readString(entry.Value, "project_id") ?? "", readString(latest[entry.Key], "id") ?? "", known?.IconUrl);
                })
                .OrderBy(update => update.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // Merkt sich Name, Version und Symbol von Dateien, die nicht über AxoClient installiert wurden.
        private async Task remember(string id, Dictionary<string, JsonElement> installed, Dictionary<string, string> fileByHash, CancellationToken cancellationToken)
        {
            var known = await readMeta(id, cancellationToken);
            var unknown = installed
                .Where(entry => fileByHash.TryGetValue(entry.Key, out var file)
                    && (known.GetValueOrDefault(baseName(file)) is not { } meta || meta.Version != readString(entry.Value, "version_number")))
                .Select(entry => (File: baseName(fileByHash[entry.Key]), Version: entry.Value, ProjectId: readString(entry.Value, "project_id") ?? ""))
                .Where(entry => modrinthId().IsMatch(entry.ProjectId))
                .ToList();
            if (unknown.Count == 0)
            {
                return;
            }

            var ids = JsonSerializer.Serialize(unknown.Select(entry => entry.ProjectId).Distinct());
            using var projects = JsonDocument.Parse(await _api.GetString($"{Modrinth}/projects?ids={Uri.EscapeDataString(ids)}", TimeSpan.FromMinutes(10), cancellationToken));
            var byId = projects.RootElement.EnumerateArray().ToDictionary(project => readString(project, "id") ?? "", project => project);
            await _lock.WaitAsync(cancellationToken);
            try
            {
                var meta = await readMeta(id, cancellationToken);
                foreach (var entry in unknown)
                {
                    if (byId.TryGetValue(entry.ProjectId, out var project))
                    {
                        meta[entry.File] = new AddonMeta(entry.ProjectId, await _textHelper.Clean(readString(project, "title"), 100),
                            readString(entry.Version, "version_number") ?? "", safeUrl(readString(project, "icon_url")));
                    }
                }
                await writeMeta(id, meta, cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task UpdateAddons(string id, IReadOnlyList<ServerAddonUpdate> updates, JobContext job)
        {
            var server = await _servers.Get(id, job.Token);
            var target = addonTarget(server.Software);
            // Ein laufender Server hält seine Dateien offen, sie lassen sich dann nicht ersetzen.
            if (await _servers.IsRunning(id))
            {
                throw new AxoException("localServers.addons.stopFirst");
            }

            await _lock.WaitAsync(job.Token);
            try
            {
                var meta = await readMeta(id, job.Token);
                for (var index = 0; index < updates.Count; index++)
                {
                    await job.Report((double)index / updates.Count, new TextRef("content.updating", ("name", updates[index].Name)));
                    await install(server, target, updates[index].ProjectId, updates[index].VersionId, meta, job, 0);
                    await writeMeta(id, meta, job.Token);
                }
            }
            finally
            {
                _lock.Release();
                _events.Publish("servers.changed");
            }
            await job.Report(1);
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

            var hashes = file.GetProperty("hashes");
            await _downloads.Download(new DownloadRequest(
                file.GetProperty("url").GetString()!, path,
                hashes.TryGetProperty("sha1", out var sha1) ? sha1.GetString() : null,
                hashes.TryGetProperty("sha512", out var sha512) ? sha512.GetString() : null,
                file.TryGetProperty("size", out var size) ? size.GetInt64() : null), null, job.Token);

            // Erst wenn die neue Fassung da ist, verschwindet die alte. War sie ausgeschaltet, bleibt es dabei.
            var disabled = false;
            foreach (var old in meta.Where(entry => entry.Value.ProjectId == realId).Select(entry => entry.Key).ToList())
            {
                foreach (var candidate in new[] { old, old + ".disabled" })
                {
                    var oldPath = _pathGuard.SafeCombine(directory, candidate);
                    if (oldPath != null && File.Exists(oldPath) && !string.Equals(oldPath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        disabled |= candidate != old;
                        File.Delete(oldPath);
                    }
                }
                meta.Remove(old);
            }

            if (disabled)
            {
                File.Move(path, path + ".disabled", overwrite: true);
            }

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
            await Task.Run(() => Recycle.File(path), cancellationToken);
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
