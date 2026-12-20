using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.DataModel.Servers;
using AxoClient.Game.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Servers.Contract;

namespace AxoClient.Servers
{
    public sealed partial class LocalServerManager : ILocalServerManager
    {
        private readonly AppPaths _paths;
        private readonly IServerJava _serverJava;
        private readonly IDownloadManager _downloads;
        private readonly IProcessRunner _processes;
        private readonly IJobManager _jobs;
        private readonly IActivityTracker _activity;
        private readonly ICrashAnalyzer _crashAnalyzer;
        private readonly IPortForwarding _upnp;
        private readonly IEventHub _events;
        private readonly ITextHelper _textHelper;
        private readonly IPathGuard _pathGuard;
        private readonly IAppLog _appLog;
        private readonly IImageFormats _imageFormats;
        private readonly IServerImport _serverImport;
        private readonly IServerLeftovers _leftovers;
        private readonly IServerPerformance _performance;
        private readonly IGameVersionHelper _gameVersionHelper;
        private readonly IJsonStoreFactory _jsonStoreFactory;
        private readonly Dictionary<ServerSoftware, IServerSoftware> _softwares;
        private readonly ConcurrentDictionary<string, HashSet<string>> _players = new();
        private readonly ConcurrentDictionary<string, Task> _watches = new();
        private readonly ConcurrentDictionary<string, PortMapping> _mappings = new();
        private readonly ConcurrentDictionary<string, TextRef> _internetProblems = new();
        private readonly ConcurrentDictionary<string, Task> _stoppingLeftovers = new();

        public LocalServerManager(
            AppPaths paths,
            IEnumerable<IServerSoftware> softwares,
            IServerJava serverJava,
            IDownloadManager downloads,
            IProcessRunner processes,
            IJobManager jobs,
            IActivityTracker activity,
            ICrashAnalyzer crashAnalyzer,
            IPortForwarding upnp,
            IEventHub events,
            ITextHelper textHelper,
            IPathGuard pathGuard,
            IAppLog appLog,
            IImageFormats imageFormats,
            IServerImport serverImport,
            IServerLeftovers leftovers,
            IServerPerformance performance,
            IGameVersionHelper gameVersionHelper,
            IJsonStoreFactory jsonStoreFactory)
        {
            _paths = paths;
            _serverJava = serverJava;
            _downloads = downloads;
            _processes = processes;
            _jobs = jobs;
            _activity = activity;
            _crashAnalyzer = crashAnalyzer;
            _upnp = upnp;
            _events = events;
            _textHelper = textHelper;
            _pathGuard = pathGuard;
            _appLog = appLog;
            _imageFormats = imageFormats;
            _serverImport = serverImport;
            _leftovers = leftovers;
            _performance = performance;
            _gameVersionHelper = gameVersionHelper;
            _jsonStoreFactory = jsonStoreFactory;
            _softwares = softwares.ToDictionary(software => software.Type);
        }

        public Task<string> ProcessKey(string id) => Task.FromResult("server:" + id);

        private async Task<JsonStore<LocalServer>> store(string id) => _jsonStoreFactory.Create<LocalServer>(_paths.Fs, await _paths.ServerJson(_textHelper.RequireId(id)));

        public Task<IServerSoftware> Software(ServerSoftware type) => Task.FromResult(_softwares[type]);

        public Task<IReadOnlyList<ServerVersionInfo>> Versions(ServerSoftware type, CancellationToken cancellationToken) =>
            _softwares[type].ListVersions(cancellationToken);

        public async Task<IReadOnlyList<ServerView>> List(CancellationToken cancellationToken = default)
        {
            var directories = _paths.ServerDirectories();
            if (directories.Count == 0)
            {
                return [];
            }

            // Meist läuft nichts von früher, dann reicht eine Suche je Ablageort.
            var anyServerProcess = false;
            foreach (var place in directories.Select(directory => Path.GetDirectoryName(directory)!).Distinct())
            {
                anyServerProcess |= (await _leftovers.Find(place)).Count > 0;
            }

            var views = new List<ServerView>();
            foreach (var directory in directories)
            {
                var id = Path.GetFileName(directory);
                if (!_textHelper.IsValidId(id) || !File.Exists(await _paths.ServerJson(id)))
                {
                    continue;
                }

                views.Add(await view(await (await store(id)).Load(cancellationToken), anyServerProcess, cancellationToken));
            }
            return views.OrderByDescending(serverView => serverView.Running).ThenBy(serverView => serverView.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public async Task<LocalServer> Get(string id, CancellationToken cancellationToken = default)
        {
            if (!File.Exists(await _paths.ServerJson(_textHelper.RequireId(id))))
            {
                throw new AxoException("servers.notFound");
            }

            var server = await (await store(id)).Load(cancellationToken);
            server.Id = id;
            return server;
        }

        private async Task<ServerView> view(LocalServer server, bool anyServerProcess, CancellationToken cancellationToken)
        {
            var running = await _processes.Get(await ProcessKey(server.Id));
            var processId = running?.Pid;
            if (running == null && anyServerProcess && await leftoversOf(server.Id) is { Count: > 0 } leftovers)
            {
                processId = leftovers[0];
            }

            var detached = running == null && processId != null;
            long? memory = null;
            var startedAt = running?.StartedAt;
            if (processId != null)
            {
                try
                {
                    using var process = Process.GetProcessById(processId.Value);
                    memory = process.WorkingSet64 / 1024 / 1024;
                    startedAt ??= process.StartTime;
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }
            }
            var uptime = await _activity.Load(await _paths.UptimeJson(server.Id));
            var mods = server.Software == ServerSoftware.Fabric
                ? Directory.Exists(Path.Combine(_paths.ServerData(server.Id), "mods"))
                    ? Directory.EnumerateFiles(Path.Combine(_paths.ServerData(server.Id), "mods"), "*.jar").Count()
                    : 0
                : (int?)null;
            var players = _players.TryGetValue(server.Id, out var set) && running != null ? set.Order().ToList() : [];
            return new ServerView(server.Id, server.Name, server.Software, server.Version, server.Port, server.MaxPlayers,
                server.MemoryMb, server.OpenToInternet, server.EulaAccepted, processId != null,
                running?.StopRequested == true || (detached && _stoppingLeftovers.ContainsKey(server.Id)), detached, players.Count, players, memory,
                startedAt,
                _mappings.TryGetValue(server.Id, out var mapping) ? $"{mapping.PublicIp}:{mapping.Port}" : null,
                _internetProblems.GetValueOrDefault(server.Id),
                $"/axo/server-icon-local/{server.Id}?v={await iconVersion(server.Id)}", await bannerUrl(server.Id),
                server.GradientOnly, server.PanoramaView, mods, uptime.TotalSeconds);
        }

        private Task<long> iconVersion(string id)
        {
            var icon = Path.Combine(_paths.ServerData(id), "server-icon.png");
            return Task.FromResult(File.Exists(icon) ? File.GetLastWriteTimeUtc(icon).Ticks % 1_000_000_007 : 0);
        }

        public string? IconPath(string id)
        {
            if (!_textHelper.IsValidId(id))
            {
                return null;
            }

            var icon = Path.Combine(_paths.ServerData(id), "server-icon.png");
            return File.Exists(icon) ? icon : null;
        }

        public string? BannerPath(string id)
        {
            if (!_textHelper.IsValidId(id))
            {
                return null;
            }

            var banner = Path.Combine(_paths.Server(id), "banner.img");
            return File.Exists(banner) ? banner : null;
        }

        private Task<string?> bannerUrl(string id)
        {
            var banner = BannerPath(id);
            return Task.FromResult(banner == null ? null : $"/axo/server-banner-local/{id}?v={File.GetLastWriteTimeUtc(banner).Ticks % 1_000_000_007}");
        }

        public async Task SetImage(string id, bool banner, byte[]? data, CancellationToken cancellationToken = default)
        {
            await Get(id, cancellationToken);
            var path = banner ? Path.Combine(_paths.Server(id), "banner.img") : Path.Combine(_paths.ServerData(id), "server-icon.png");
            if (data == null)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            else
            {
                if (data.Length > _imageFormats.MaxImageBytes || !await _imageFormats.IsPngOrJpeg(data))
                {
                    throw new AxoException("errors.invalidImage");
                }

                if (!banner && await _imageFormats.PngSize(data) != (64, 64))
                {
                    throw new AxoException("localServers.iconSize");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllBytesAsync(path, data, cancellationToken);
            }
            _events.Publish("servers.changed");
        }

        public async Task SetBackdrop(string id, bool gradientOnly, int panoramaView, CancellationToken cancellationToken = default)
        {
            var server = await Get(id, cancellationToken);
            File.Delete(Path.Combine(_paths.Server(id), "banner.img"));
            server.GradientOnly = gradientOnly;
            server.PanoramaView = Math.Clamp(panoramaView, 0, 3);
            await (await store(id)).Save(server, cancellationToken);
            _events.Publish("servers.changed");
        }

        public async Task<LocalServer> Create(ServerRequest request, CancellationToken cancellationToken = default)
        {
            var server = await validate(new LocalServer { CreatedAt = DateTimeOffset.UtcNow }, request);
            var id = await _textHelper.NewId(server.Name);
            while (Directory.Exists(_paths.Server(id)))
            {
                id = await _textHelper.NewId(server.Name);
            }

            server.Id = id;
            if (request.Folder != null)
            {
                _paths.PlaceServer(id, Directory.CreateDirectory(Path.Combine(request.Folder, id)).FullName);
            }

            Directory.CreateDirectory(_paths.ServerData(id));
            await (await store(id)).Save(server, cancellationToken);
            _events.Publish("servers.changed");
            return server;
        }

        public async Task<LocalServer> Import(ServerRequest request, string folder, JobContext job)
        {
            var server = await Create(request, job.Token);
            try
            {
                await job.Status("localServers.import.copying");
                var failed = await Task.Run(async () => await _serverImport.CopyInto(folder, _paths.ServerData(server.Id), job), job.Token);
                if (failed > 0)
                {
                    _appLog.Warn($"Server-Import \"{server.Name}\": {failed} Dateien nicht kopiert");
                }
            }
            catch
            {
                await Delete(server.Id);
                throw;
            }
            _events.Publish("servers.changed");
            return server;
        }

        public async Task<LocalServer> Update(string id, ServerRequest request, CancellationToken cancellationToken = default)
        {
            var server = await validate(await Get(id, cancellationToken), request);
            await (await store(id)).Save(server, cancellationToken);
            _events.Publish("servers.changed");
            return server;
        }

        private async Task<LocalServer> validate(LocalServer server, ServerRequest serverRequest)
        {
            server.Name = await _textHelper.Clean(serverRequest.Name, 60) is { Length: > 0 } cleanName ? cleanName : throw new AxoException("servers.nameMissing");
            if (!await _gameVersionHelper.IsSafeVersion(serverRequest.Version))
            {
                throw new AxoException("servers.versionMissing");
            }

            server.Software = serverRequest.Software;
            server.Version = serverRequest.Version;
            server.Port = serverRequest.Port is >= 1024 and <= 65535 ? serverRequest.Port : throw new AxoException("servers.portInvalid");
            server.MaxPlayers = Math.Clamp(serverRequest.MaxPlayers, 1, 500);
            server.MemoryMb = Math.Clamp(serverRequest.MemoryMb, 512, 32768);
            server.OpenToInternet = serverRequest.OpenToInternet;
            server.EulaAccepted = serverRequest.EulaAccepted;
            return server;
        }

        public async Task<int> NextFreePort(CancellationToken cancellationToken = default)
        {
            var used = (await List(cancellationToken)).Select(serverView => serverView.Port).ToHashSet();
            var port = 25565;
            while (used.Contains(port))
            {
                port++;
            }

            return port;
        }

        public async Task Delete(string id, CancellationToken cancellationToken = default)
        {
            if (await IsRunning(id))
            {
                throw new AxoException("servers.running");
            }

            var directory = _paths.Server(_textHelper.RequireId(id));
            if (Directory.Exists(directory))
            {
                await Task.Run(() => Recycle.Directory(directory), cancellationToken);
            }

            _paths.PlaceServer(id, null);

            _events.Publish("servers.changed");
        }

        private Task<IReadOnlyList<int>> leftoversOf(string id) => _leftovers.Find(_paths.Server(_textHelper.RequireId(id)));

        public async Task<bool> IsRunning(string id) =>
            await _processes.Get(await ProcessKey(id)) != null || (await leftoversOf(id)).Count > 0;

        public async Task Start(string id)
        {
            if (await _jobs.IsRunning("server.start", id))
            {
                throw new AxoException("servers.alreadyStarting");
            }

            {
                await _jobs.Run("server.start", new TextRef("servers.starting"), async job =>
            {
                var server = await Get(id, job.Token);
                var software = _softwares[server.Software];
                if (!software.IsProxy && !server.EulaAccepted)
                {
                    throw new AxoException("servers.eulaMissing");
                }

                if (await _processes.Get(await ProcessKey(id)) != null)
                {
                    return;
                }

                var data = _paths.ServerData(id);
                Directory.CreateDirectory(data);
                if (await leftoversOf(id) is { Count: > 0 } leftovers)
                {
                    _appLog.Warn($"Server \"{id}\" läuft noch aus einer früheren Sitzung und wird beendet");
                    await job.Status("servers.stoppingLeftover");
                    await _leftovers.Stop(leftovers, TimeSpan.FromSeconds(40), job.Token);
                }

                if (await _leftovers.IsWorldLocked(data))
                {
                    throw new AxoException("servers.worldInUse");
                }

                var jarName = $"{server.Software.ToString().ToLowerInvariant()}-{server.Version}.jar";
                var jar = Path.Combine(_paths.Server(id), jarName);
                if (server.InstalledFor != $"{server.Software}:{server.Version}" || !File.Exists(jar))
                {
                    await job.Status("servers.downloadingJar");
                    var request = await software.ResolveJar(server.Version, jar, job.Token);
                    await _downloads.Download(request, await job.Range(0, 0.6), job.Token);
                    foreach (var old in Directory.EnumerateFiles(_paths.Server(id), "*.jar").Where(file => file != jar))
                    {
                        File.Delete(old);
                    }

                    server.InstalledJar = jarName;
                    server.InstalledFor = $"{server.Software}:{server.Version}";
                    await (await store(id)).Save(server, job.Token);
                }

                var javaExePath = await _serverJava.Ensure(await software.RequiredJava(server.Version), job.Sub(0.6, 0.9));
                await writeConfig(server, software, job.Token);

                var processStartInfo = new ProcessStartInfo(javaExePath) { WorkingDirectory = data };
                processStartInfo.ArgumentList.Add($"-Xmx{server.MemoryMb}M");
                processStartInfo.ArgumentList.Add($"-Xms{Math.Min(1024, server.MemoryMb)}M");
                processStartInfo.ArgumentList.Add("-jar");
                processStartInfo.ArgumentList.Add(jar);
                if (!software.IsProxy)
                {
                    processStartInfo.ArgumentList.Add("nogui");
                }

                _players[id] = [];
                var running = await _processes.Start(await ProcessKey(id), processStartInfo);
                running.LineReceived += line => _ = onLine(server, line);
                _watches[id] = watch(server, running);
                _performance.Watch(server, running, () => _players.TryGetValue(id, out var online) ? online.Count : 0);

                if (server.OpenToInternet)
                {
                    _ = openPort(server);
                }

                _events.Publish("servers.changed");
                await job.Report(1);
            }, id);
                return;
            }
        }

        public async Task Stop(string id)
        {
            var running = await _processes.Get(await ProcessKey(id));
            if (running == null)
            {
                await _stoppingLeftovers.GetOrAdd(id, stopLeftovers);
                return;
            }

            var server = await Get(id);
            var stopping = running.Stop(_softwares[server.Software].IsProxy ? "end" : "stop", TimeSpan.FromSeconds(40));
            // Ab hier meldet die Ansicht "wird gestoppt", bis der Server seine Welt gespeichert hat.
            _events.Publish("servers.changed");
            await stopping;
        }

        // Server, die ein hart beendetes AxoClient zurückgelassen hat.
        private async Task stopLeftovers(string id)
        {
            await Task.Yield();
            try
            {
                if (await leftoversOf(id) is { Count: > 0 } leftovers)
                {
                    _events.Publish("servers.changed");
                    await _leftovers.Stop(leftovers, TimeSpan.FromSeconds(40));
                }
            }
            finally
            {
                _stoppingLeftovers.TryRemove(id, out _);
                _events.Publish("servers.changed");
            }
        }

        public async Task StopAll()
        {
            var ids = _processes.All.Where(process => !process.HasExited && process.Key.StartsWith("server:")).Select(process => process.Key["server:".Length..]).ToList();
            var leftovers = (await List()).Where(serverView => serverView.Detached).Select(serverView => serverView.Id).ToList();
            await Task.WhenAll(ids.Concat(leftovers).Select(Stop));
            // Danach noch Laufzeit speichern und Portfreigabe schließen.
            await Task.WhenAll(ids.Select(id => _watches.GetValueOrDefault(id, Task.CompletedTask)));
        }

        public async Task SendCommand(string id, string command)
        {
            var running = await _processes.Get(await ProcessKey(id))
                ?? throw new AxoException(await IsRunning(id) ? "servers.detached" : "servers.notRunning");
            var clean = (await _textHelper.Clean(command, 500)).TrimStart('/');
            if (clean.Length > 0)
            {
                await running.WriteLine(clean);
            }
        }

        public async Task<IReadOnlyList<LogLine>> LogOf(string id, int max = 5000) =>
            await _processes.GetIncludingExited(await ProcessKey(id)) is { } process ? await process.Lines(max) : [];

        private async Task writeConfig(LocalServer server, IServerSoftware software, CancellationToken cancellationToken)
        {
            var data = _paths.ServerData(server.Id);
            if (software.IsProxy)
            {
                var toml = Path.Combine(data, "velocity.toml");
                if (File.Exists(toml))
                {
                    var lines = (await File.ReadAllLinesAsync(toml, cancellationToken))
                        .Select(line => line.TrimStart().StartsWith("bind =") ? $"bind = \"0.0.0.0:{server.Port}\"" : line);
                    await File.WriteAllLinesAsync(toml, lines, cancellationToken);
                }
                return;
            }
            await File.WriteAllTextAsync(Path.Combine(data, "eula.txt"),
                "# Akzeptiert im AxoClient (https://aka.ms/MinecraftEULA)\neula=true\n", cancellationToken);
            var propertiesFile = Path.Combine(data, "server.properties");
            var properties = File.Exists(propertiesFile) ? (await File.ReadAllLinesAsync(propertiesFile, cancellationToken)).ToList() : [];
            await setProperty(properties, "server-port", server.Port.ToString());
            await setProperty(properties, "max-players", server.MaxPlayers.ToString());
            if (!properties.Any(line => line.StartsWith("motd=")))
            {
                await setProperty(properties, "motd", server.Name.Replace("\\", ""));
            }

            await File.WriteAllLinesAsync(propertiesFile, properties, cancellationToken);
        }

        private Task setProperty(List<string> lines, string key, string value)
        {
            var index = lines.FindIndex(line => line.StartsWith(key + "="));
            if (index >= 0)
            {
                lines[index] = $"{key}={value}";
            }
            else
            {
                lines.Add($"{key}={value}");
            }

            return Task.CompletedTask;
        }

        private async Task onLine(LocalServer server, LogLine line)
        {
            if (joinedRegex().Match(line.Text) is { Success: true } joined)
            {
                var name = joined.Groups[1].Value;
                _players.GetOrAdd(server.Id, _ => []).Add(name);
                _events.Publish("notify", new
                {
                    type = "serverPlayerJoined",
                    text = new TextRef("notifications.serverPlayerJoined", ("player", name), ("server", server.Name)),
                    serverId = server.Id
                });
                _events.Publish("servers.changed");
            }
            else if (leftRegex().Match(line.Text) is { Success: true } left)
            {
                if (_players.TryGetValue(server.Id, out var set))
                {
                    set.Remove(left.Groups[1].Value);
                }

                _events.Publish("servers.changed");
            }
            _events.Publish("console.line", new { key = await ProcessKey(server.Id), line });
        }

        private async Task watch(LocalServer server, RunningProcess running)
        {
            var exit = await running.Exited;
            await _activity.AddSession(await _paths.UptimeJson(server.Id), ActivitySessionKind.Uptime, running.StartedAt, DateTimeOffset.Now);
            if (_mappings.TryRemove(server.Id, out var mapping))
            {
                await _upnp.Close(mapping);
            }

            _internetProblems.TryRemove(server.Id, out _);
            _players.TryRemove(server.Id, out _);
            _events.Publish("servers.changed");

            if (running.StopRequested || exit == 0)
            {
                return;
            }

            var analysis = await _crashAnalyzer.Analyze(new CrashInput(exit, null, null, await running.Tail(), null), null, server: true);
            _events.Publish("notify", new
            {
                type = "serverCrashed",
                text = new TextRef("notifications.serverCrashed", ("server", server.Name)),
                serverId = server.Id
            });
            _events.Publish("server.crashed", new { serverId = server.Id, serverName = server.Name, analysis });
        }

        private async Task openPort(LocalServer server)
        {
            try
            {
                var mapping = await _upnp.Open(server.Port, $"AxoClient {server.Name}", CancellationToken.None);
                _mappings[server.Id] = mapping;
            }
            catch (AxoException exception)
            {
                _internetProblems[server.Id] = exception.Text;
            }
            _events.Publish("servers.changed");
        }

        public async Task RunCrashAction(string id, string action, string? file)
        {
            var server = await Get(id);
            switch (action)
            {
                case "acceptEula":
                    server.EulaAccepted = true;
                    break;
                case "changePort":
                    server.Port = await NextFreePort() is var freePort && freePort == server.Port ? freePort + 1 : freePort;
                    break;
                case "increaseRam":
                    server.MemoryMb = Math.Min(server.MemoryMb + 2048, 32768);
                    break;
                case "disablePlugin":
                    {
                        var plugins = Path.Combine(_paths.ServerData(id), "plugins");
                        var name = Path.GetFileName(file ?? "");
                        var path = _pathGuard.SafeCombine(plugins, name.EndsWith(".jar") ? name : name + ".jar");
                        if (path != null && File.Exists(path))
                        {
                            File.Move(path, path + ".disabled", overwrite: true);
                        }

                        break;
                    }
                default:
                    throw new AxoException("errors.invalidInput");
            }
            await (await store(id)).Save(server);
            _events.Publish("servers.changed");
        }

        public bool AnyRunning => _processes.AnyRunning(processKey => processKey.StartsWith("server:"));

        [GeneratedRegex(@"\]: ([A-Za-z0-9_]{3,16}) joined the game")]
        private partial Regex joinedRegex();

        [GeneratedRegex(@"\]: ([A-Za-z0-9_]{3,16}) left the game")]
        private partial Regex leftRegex();
    }
}
