using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.DataModel.Settings;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;

namespace AxoClient.Instances
{
    /// <summary>
    /// Geteilte Einstellungen. Das Profil liegt in <c>sync/</c>: <c>options.txt</c> (nur geteilte Schlüssel und die
    /// Datenversion), <c>servers.json</c> und <c>resourcepacks/</c>. Je laufender Instanz merkt sich <c>sync/snapshots/</c>
    /// den Stand beim Start; nach dem Spielen wird nur übernommen, was sich seitdem geändert hat. So überschreiben sich zwei
    /// Instanzen nicht gegenseitig mit alten Werten.
    /// </summary>
    public sealed class SettingsSync : ISettingsSync
    {
        private readonly AppPaths _paths;
        private readonly IServerListManager _servers;
        private readonly ISyncMerge _merge;
        private readonly IPathGuard _pathGuard;
        private readonly ITextHelper _textHelper;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public SettingsSync(AppPaths paths, IServerListManager servers, ISyncMerge merge, IPathGuard pathGuard, ITextHelper textHelper,
            IJsonHelper jsonHelper, IAppLog appLog)
        {
            _paths = paths;
            _servers = servers;
            _merge = merge;
            _pathGuard = pathGuard;
            _textHelper = textHelper;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
        }

        private string profileOptions => Path.Combine(_paths.Sync, "options.txt");
        private string profileServers => Path.Combine(_paths.Sync, "servers.json");
        private string profilePacks => Path.Combine(_paths.Sync, "resourcepacks");
        private string snapshotFile(string instanceId) => Path.Combine(_paths.Sync, "snapshots", _textHelper.RequireId(instanceId) + ".json");

        public bool HasProfile => File.Exists(profileOptions) || File.Exists(profileServers);

        public async Task BeforeStart(LaunchContext context, CancellationToken cancellationToken)
        {
            var settings = context.Settings.Sync;
            if (!settings.Enabled || !context.Instance.SyncSettings)
            {
                return;
            }

            await _lock.WaitAsync(cancellationToken);
            try
            {
                var snapshot = new Snapshot();
                var optionsFile = Path.Combine(context.GameDir, "options.txt");
                var (profile, version) = readProfileOptions();
                if (profile.Count > 0)
                {
                    var current = File.Exists(optionsFile) ? await File.ReadAllTextAsync(optionsFile, cancellationToken) : null;
                    await writeAtomic(optionsFile, _merge.ApplyOptions(current, profile, version, settings), cancellationToken);
                }
                if (File.Exists(optionsFile))
                {
                    snapshot.Options = sharedOptions(await File.ReadAllTextAsync(optionsFile, cancellationToken), settings);
                }

                if (settings.Servers)
                {
                    var instanceServers = serversOf(context.Instance.Id);
                    if (File.Exists(profileServers))
                    {
                        await _servers.Replace(context.Instance.Id, _merge.ApplyServers(readProfileServers(), instanceServers));
                    }
                    snapshot.Servers = serversOf(context.Instance.Id).Select(server => new SyncedServer(server.Name, server.Address)).ToList();
                }

                if (settings.ResourcePacks)
                {
                    var target = Path.Combine(context.GameDir, "resourcepacks");
                    copyMissing(profilePacks, target);
                    snapshot.Packs = filesIn(target);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(snapshotFile(context.Instance.Id))!);
                await writeAtomic(snapshotFile(context.Instance.Id), _jsonHelper.Serialize(snapshot), cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
        }

        public void OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
            if (!context.Settings.Sync.Enabled || !context.Instance.SyncSettings)
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await capture(context.Instance.Id, context.GameDir, context.Settings.Sync, seed: false, CancellationToken.None);
                }
                catch (Exception exception) when (exception is IOException or JsonException or AxoException or UnauthorizedAccessException)
                {
                    _appLog.Warn("Geteilte Einstellungen nach dem Spielen nicht übernommen", exception);
                }
            });
        }

        public Task Seed(string instanceId, SyncSettings settings, CancellationToken cancellationToken) =>
            capture(instanceId, _paths.GameDirectory(_textHelper.RequireId(instanceId)), settings, seed: true, cancellationToken);

        /// <summary>Änderungen der Instanz ins Profil. Beim ausdrücklichen Übernehmen (seed) zählt alles als geändert.</summary>
        private async Task capture(string instanceId, string gameDir, SyncSettings settings, bool seed, CancellationToken cancellationToken)
        {
            await _lock.WaitAsync(cancellationToken);
            try
            {
                var snapshot = seed ? new Snapshot { Options = [], Servers = [], Packs = [] } : readSnapshot(instanceId);
                Directory.CreateDirectory(_paths.Sync);

                var optionsFile = Path.Combine(gameDir, "options.txt");
                if (File.Exists(optionsFile))
                {
                    var text = await File.ReadAllTextAsync(optionsFile, cancellationToken);
                    var (profile, _) = readProfileOptions();
                    var instance = sharedOptions(text, settings);
                    if (_merge.CaptureOptions(instance, snapshot?.Options, profile, settings) || seed)
                    {
                        // Datenversion der Instanz, aus der zuletzt etwas kam: so liest Minecraft eine neu angelegte Datei richtig
                        var version = _merge.ParseOptions(text).FirstOrDefault(entry => entry.Key == "version").Value;
                        var lines = (version != null ? new[] { "version:" + version } : [])
                            .Concat(profile.Select(entry => entry.Key + ":" + entry.Value));
                        await writeAtomic(profileOptions, string.Join('\n', lines) + "\n", cancellationToken);
                    }
                }

                if (settings.Servers)
                {
                    var atStart = seed ? null : snapshot?.Servers?.Select(server => (server.Name, server.Address)).ToList();
                    var merged = seed
                        ? serversOf(instanceId)
                        : _merge.CaptureServers(File.Exists(profileServers) ? readProfileServers() : [], atStart, serversOf(instanceId));
                    await writeAtomic(profileServers, _jsonHelper.Serialize(merged.Select(server => new SyncedServer(server.Name, server.Address)).ToList()),
                        cancellationToken);
                }

                if (settings.ResourcePacks)
                {
                    // Neue Pakete wandern ins Profil; gelöschte bleiben dort (andere Instanzen nutzen sie vielleicht)
                    var source = Path.Combine(gameDir, "resourcepacks");
                    var before = snapshot?.Packs?.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
                    copyMissing(source, profilePacks, name => seed || !before.Contains(name));
                }

                var file = snapshotFile(instanceId);
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            finally
            {
                _lock.Release();
            }
        }

        private Dictionary<string, string> sharedOptions(string text, SyncSettings settings) =>
            _merge.ParseOptions(text).Where(entry => _merge.IsShared(entry.Key, settings))
                .GroupBy(entry => entry.Key).ToDictionary(group => group.Key, group => group.Last().Value);

        private (Dictionary<string, string> Options, string? Version) readProfileOptions()
        {
            if (!File.Exists(profileOptions))
            {
                return ([], null);
            }

            var entries = _merge.ParseOptions(File.ReadAllText(profileOptions));
            var version = entries.FirstOrDefault(entry => entry.Key == "version").Value;
            return (entries.Where(entry => entry.Key != "version").GroupBy(entry => entry.Key).ToDictionary(group => group.Key, group => group.Last().Value),
                version);
        }

        private List<(string Name, string Address)> readProfileServers()
        {
            try
            {
                return (_jsonHelper.Deserialize<List<SyncedServer>>(File.ReadAllText(profileServers)) ?? [])
                    .Select(server => (server.Name, server.Address)).ToList();
            }
            catch (JsonException exception)
            {
                _appLog.Warn("Gemeinsame Serverliste nicht lesbar", exception);
                return [];
            }
        }

        private List<(string Name, string Address)> serversOf(string instanceId) =>
            _servers.List(instanceId).Select(server => (server.Name, server.Address)).ToList();

        private Snapshot? readSnapshot(string instanceId)
        {
            var file = snapshotFile(instanceId);
            try
            {
                return File.Exists(file) ? _jsonHelper.Deserialize<Snapshot>(File.ReadAllText(file)) : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private List<string> filesIn(string directory) =>
            Directory.Exists(directory) ? Directory.EnumerateFiles(directory).Select(Path.GetFileName).OfType<string>().ToList() : [];

        /// <summary>Ressourcenpakete (Dateien, keine Ordner) kopieren, die im Ziel fehlen.</summary>
        private void copyMissing(string from, string to, Func<string, bool>? include = null)
        {
            if (!Directory.Exists(from))
            {
                return;
            }

            Directory.CreateDirectory(to);
            foreach (var file in Directory.EnumerateFiles(from))
            {
                var name = Path.GetFileName(file);
                if (!_pathGuard.IsSafeFileName(name) || !(include?.Invoke(name) ?? true) || File.Exists(Path.Combine(to, name)))
                {
                    continue;
                }

                File.Copy(file, Path.Combine(to, name));
            }
        }

        private async Task writeAtomic(string file, string text, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temp = file + ".tmp";
            await File.WriteAllTextAsync(temp, text, cancellationToken);
            File.Move(temp, file, overwrite: true);
        }

        private sealed class Snapshot
        {
            public Dictionary<string, string>? Options { get; set; }
            public List<SyncedServer>? Servers { get; set; }
            public List<string>? Packs { get; set; }
        }

        private sealed record SyncedServer(string Name, string Address);
    }
}
