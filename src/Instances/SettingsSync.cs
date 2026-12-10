using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.DataModel.Settings;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;

namespace AxoClient.Instances
{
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
        private Task<string> snapshotFile(string instanceId) => Task.FromResult(Path.Combine(_paths.Sync, "snapshots", _textHelper.RequireId(instanceId) + ".json"));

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
                var (profile, version) = await readProfileOptions();
                if (profile.Count > 0)
                {
                    var current = File.Exists(optionsFile) ? await File.ReadAllTextAsync(optionsFile, cancellationToken) : null;
                    await writeAtomic(optionsFile, await _merge.ApplyOptions(current, profile, version, settings), cancellationToken);
                }
                if (File.Exists(optionsFile))
                {
                    snapshot.Options = await sharedOptions(await File.ReadAllTextAsync(optionsFile, cancellationToken), settings);
                }

                if (settings.Servers)
                {
                    var instanceServers = await serversOf(context.Instance.Id);
                    if (File.Exists(profileServers))
                    {
                        await _servers.Replace(context.Instance.Id, await _merge.ApplyServers(await readProfileServers(), instanceServers));
                    }
                    snapshot.Servers = (await serversOf(context.Instance.Id)).Select(server => new SyncedServer(server.Name, server.Address)).ToList();
                }

                if (settings.ResourcePacks)
                {
                    var target = Path.Combine(context.GameDir, "resourcepacks");
                    await copyMissing(profilePacks, target);
                    snapshot.Packs = await filesIn(target);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(await snapshotFile(context.Instance.Id))!);
                await writeAtomic(await snapshotFile(context.Instance.Id), await _jsonHelper.Serialize(snapshot), cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
        }

        public Task OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
            if (!context.Settings.Sync.Enabled || !context.Instance.SyncSettings)
            {
                return Task.CompletedTask;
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
            return Task.CompletedTask;
        }

        public Task Seed(string instanceId, SyncSettings settings, CancellationToken cancellationToken) =>
            capture(instanceId, _paths.GameDirectory(_textHelper.RequireId(instanceId)), settings, seed: true, cancellationToken);

        private async Task capture(string instanceId, string gameDir, SyncSettings settings, bool seed, CancellationToken cancellationToken)
        {
            await _lock.WaitAsync(cancellationToken);
            try
            {
                var snapshot = seed ? new Snapshot { Options = [], Servers = [], Packs = [] } : await readSnapshot(instanceId);
                Directory.CreateDirectory(_paths.Sync);

                var optionsFile = Path.Combine(gameDir, "options.txt");
                if (File.Exists(optionsFile))
                {
                    var text = await File.ReadAllTextAsync(optionsFile, cancellationToken);
                    var (profile, _) = await readProfileOptions();
                    var instance = await sharedOptions(text, settings);
                    if (await _merge.CaptureOptions(instance, snapshot?.Options, profile, settings) || seed)
                    {
                        var version = (await _merge.ParseOptions(text)).FirstOrDefault(entry => entry.Key == "version").Value;
                        var lines = (version != null ? new[] { "version:" + version } : [])
                            .Concat(profile.Select(entry => entry.Key + ":" + entry.Value));
                        await writeAtomic(profileOptions, string.Join('\n', lines) + "\n", cancellationToken);
                    }
                }

                if (settings.Servers)
                {
                    var atStart = seed ? null : snapshot?.Servers?.Select(server => (server.Name, server.Address)).ToList();
                    var merged = seed
                        ? await serversOf(instanceId)
                        : await _merge.CaptureServers(File.Exists(profileServers) ? await readProfileServers() : [], atStart, await serversOf(instanceId));
                    await writeAtomic(profileServers, await _jsonHelper.Serialize(merged.Select(server => new SyncedServer(server.Name, server.Address)).ToList()),
                        cancellationToken);
                }

                if (settings.ResourcePacks)
                {
                    var source = Path.Combine(gameDir, "resourcepacks");
                    var before = snapshot?.Packs?.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
                    await copyMissing(source, profilePacks, name => seed || !before.Contains(name));
                }

                var file = await snapshotFile(instanceId);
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

        private async Task<Dictionary<string, string>> sharedOptions(string text, SyncSettings settings) =>
            await (await _merge.ParseOptions(text)).ToAsyncEnumerable().Where(async (KeyValuePair<string, string> entry, CancellationToken _) => await _merge.IsShared(entry.Key, settings))
                .GroupBy(entry => entry.Key).ToDictionaryAsync(group => group.Key, group => group.Last().Value);

        private async Task<(Dictionary<string, string> Options, string? Version)> readProfileOptions()
        {
            if (!File.Exists(profileOptions))
            {
                return ([], null);
            }

            var entries = await _merge.ParseOptions(File.ReadAllText(profileOptions));
            var version = entries.FirstOrDefault(entry => entry.Key == "version").Value;
            return (entries.Where(entry => entry.Key != "version").GroupBy(entry => entry.Key).ToDictionary(group => group.Key, group => group.Last().Value),
                version);
        }

        private async Task<List<(string Name, string Address)>> readProfileServers()
        {
            try
            {
                return (await _jsonHelper.Deserialize<List<SyncedServer>>(File.ReadAllText(profileServers)) ?? [])
                    .Select(server => (server.Name, server.Address)).ToList();
            }
            catch (JsonException exception)
            {
                _appLog.Warn("Gemeinsame Serverliste nicht lesbar", exception);
                return [];
            }
        }

        private async Task<List<(string Name, string Address)>> serversOf(string instanceId) =>
            (await _servers.List(instanceId)).Select(server => (server.Name, server.Address)).ToList();

        private async Task<Snapshot?> readSnapshot(string instanceId)
        {
            var file = await snapshotFile(instanceId);
            try
            {
                return File.Exists(file) ? await _jsonHelper.Deserialize<Snapshot>(File.ReadAllText(file)) : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private Task<List<string>> filesIn(string directory) =>
            Task.FromResult(Directory.Exists(directory) ? Directory.EnumerateFiles(directory).Select(Path.GetFileName).OfType<string>().ToList() : []);

        private Task copyMissing(string from, string to, Func<string, bool>? include = null)
        {
            if (!Directory.Exists(from))
            {
                return Task.CompletedTask;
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

            return Task.CompletedTask;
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
