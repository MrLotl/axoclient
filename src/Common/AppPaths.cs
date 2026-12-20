using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.Text.Json;

namespace AxoClient.Common
{
    public sealed class AppPaths
    {
        private readonly Lazy<ConcurrentDictionary<string, string>> _serverPlaces;

        public AppPaths(string root, IFileSystem? fileSystem = null)
        {
            Fs = fileSystem ?? new FileSystem();
            Root = Fs.Path.GetFullPath(root);
            Servers = combine("servers");
            _serverPlaces = new(readServerPlaces);
        }

        public AppPaths()
            : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AxoClient"))
        {
        }

        public IFileSystem Fs { get; }
        public string Root { get; }

        public string LauncherJson => combine("launcher.json");
        public string RemoteHostsJson => combine("remote-hosts.json");
        public string TunnelsJson => combine("tunnels.json");
        public string AccountsJson => combine("accounts.json");
        public string StateJson => combine("state.json");
        public string TokensFile => combine("tokens.dat");
        public string NotificationsJson => combine("notifications.json");

        public string Instances => combine("instances");
        public string Servers { get; init; }
        public string Skins => combine("skins");
        public string SkinLibrary => combine("skins", "library.json");
        public string Capes => combine("capes");
        public string CapeLibrary => combine("capes", "library.json");
        public string Emotes => combine("emotes");
        public string EmoteLibrary => combine("emotes", "library.json");

        public string Game => combine("game");
        public string Versions => combine("game", "versions");
        public string Libraries => combine("game", "libraries");
        public string Assets => combine("game", "assets");

        public string Java => combine("java");
        public string Cache => combine("cache");
        public string ApiCache => combine("cache", "api");
        public string DownloadCache => combine("cache", "downloads");
        public string Heads => combine("cache", "heads");
        public string ServerIcons => combine("cache", "server-icons");
        public string Updates => combine("updates");
        public string Logs => combine("logs");
        public string BrowserLink => combine("browser-link.txt");
        public string Tmp => combine("tmp");

        public string Sync => combine("sync");

        public string ReceivedScreenshots => combine("screenshots-received");

        public string Instance(string id) => combine("instances", id);
        public Task<string> InstanceJson(string id) => Task.FromResult(combine("instances", id, "instance.json"));
        public Task<string> ContentJson(string id) => Task.FromResult(combine("instances", id, "content.json"));
        public Task<string> PlaytimeJson(string id) => Task.FromResult(combine("instances", id, "playtime.json"));
        public Task<string> PlacesJson(string id) => Task.FromResult(combine("instances", id, "places.json"));
        public Task<string> InstanceBackups(string id) => Task.FromResult(combine("instances", id, "backups"));
        public string GameDirectory(string id) => combine("instances", id, "minecraft");

        public string Server(string id) => _serverPlaces.Value.GetValueOrDefault(id) ?? Fs.Path.Combine(Servers, id);

        // Server liegen im Server-Ordner oder dort, wo sie beim Erstellen hingelegt wurden.
        public IReadOnlyList<string> ServerDirectories() =>
            (Fs.Directory.Exists(Servers) ? Fs.Directory.EnumerateDirectories(Servers) : []).Concat(_serverPlaces.Value.Values).Distinct().ToList();

        public void PlaceServer(string id, string? directory)
        {
            if (directory != null)
            {
                _serverPlaces.Value[id] = directory;
            }
            else if (!_serverPlaces.Value.TryRemove(id, out _))
            {
                return;
            }

            Fs.Directory.CreateDirectory(Root);
            Fs.File.WriteAllText(serverPlacesJson, JsonSerializer.Serialize(_serverPlaces.Value));
        }

        private string serverPlacesJson => combine("server-places.json");

        private ConcurrentDictionary<string, string> readServerPlaces() =>
            Fs.File.Exists(serverPlacesJson)
                ? new(JsonSerializer.Deserialize<Dictionary<string, string>>(Fs.File.ReadAllText(serverPlacesJson)) ?? [])
                : new();

        public Task<string> ServerJson(string id) => Task.FromResult(Fs.Path.Combine(Server(id), "server.json"));
        public Task<string> UptimeJson(string id) => Task.FromResult(Fs.Path.Combine(Server(id), "uptime.json"));
        public string ServerData(string id) => Fs.Path.Combine(Server(id), "data");

        public Task EnsureCreated()
        {
            foreach (var directory in new[]
                     {
                         Root, Instances, Servers, Skins, Capes, Emotes, Versions, Libraries, Assets, Java, ApiCache,
                         DownloadCache, Heads, ServerIcons, Updates, Logs, Tmp
                     })
            {
                Fs.Directory.CreateDirectory(directory);
            }

            return Task.CompletedTask;
        }

        private string combine(params string[] parts) => Fs.Path.Combine([Root, .. parts]);
    }
}
