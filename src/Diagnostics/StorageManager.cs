using AxoClient.Common;
using AxoClient.DataModel.Diagnostics;
using AxoClient.Diagnostics.Contract;
using AxoClient.Instances.Contract;

namespace AxoClient.Diagnostics
{
    public sealed class StorageManager : IStorageManager
    {
        private const int InactiveDays = 90;

        private const int OldLogDays = 14;
        private const int OldCrashDays = 30;

        private readonly AppPaths _paths;
        private readonly IInstanceManager _instances;
        private readonly IAppLog _appLog;
        private readonly IDirectoryHelper _directoryHelper;
        private readonly IProcessRunner _processes;

        public StorageManager(AppPaths paths, IInstanceManager instances, IAppLog appLog, IDirectoryHelper directoryHelper, IProcessRunner processes)
        {
            _paths = paths;
            _instances = instances;
            _appLog = appLog;
            _directoryHelper = directoryHelper;
            _processes = processes;
        }

        public async Task<StorageOverview> Scan(CancellationToken cancellationToken)
        {
            var list = new List<InstanceStorage>();
            var inactive = new List<InactiveInstance>();
            long backups = 0;
            long gameLogs = 0;
            var cutoff = DateTimeOffset.Now.AddDays(-InactiveDays);
            foreach (var instance in await _instances.List(cancellationToken))
            {
                var game = _paths.GameDirectory(instance.Id);
                var worlds = await _directoryHelper.Size(Path.Combine(game, "saves"));
                var mods = await _directoryHelper.Size(Path.Combine(game, "mods"));
                var all = await _directoryHelper.Size(_paths.Instance(instance.Id));
                var instanceBackups = await _directoryHelper.Size(await _paths.InstanceBackups(instance.Id));
                backups += instanceBackups;
                list.Add(new InstanceStorage(instance.Id, instance.Name, worlds, mods, Math.Max(0, all - worlds - mods - instanceBackups)));
                gameLogs += (await oldGameLogs(instance.Id)).Sum(file => file.Length);
                if (!instance.Running && (instance.LastPlayed ?? instance.CreatedAt) < cutoff)
                {
                    inactive.Add(new InactiveInstance(instance.Id, instance.Name, all, instance.LastPlayed, instance.CreatedAt));
                }
            }
            var gameSize = await _directoryHelper.Size(_paths.Game);
            var java = await _directoryHelper.Size(_paths.Java);
            var cache = await _directoryHelper.Size(_paths.Cache) + await _directoryHelper.Size(_paths.Tmp);
            var logs = await _directoryHelper.Size(_paths.Logs);
            var servers = await _directoryHelper.Size(_paths.Servers);
            var total = list.Sum(instanceStorage => instanceStorage.Worlds + instanceStorage.Mods + instanceStorage.Rest) + backups + gameSize + java + cache + logs + servers;
            return new StorageOverview(list.OrderByDescending(instanceStorage => instanceStorage.Worlds + instanceStorage.Mods + instanceStorage.Rest).ToList(), backups, gameSize, java, cache, logs,
                servers, total, gameLogs, inactive.OrderByDescending(inactiveInstance => inactiveInstance.Size).ToList());
        }

        public async Task<long> CleanGameLogs()
        {
            long freed = 0;
            foreach (var id in await _instances.Ids())
            {
                foreach (var file in await oldGameLogs(id))
                {
                    try
                    {
                        var size = file.Length;
                        file.Delete();
                        freed += size;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
            return freed;
        }

        private async Task<IReadOnlyList<FileInfo>> oldGameLogs(string instanceId)
        {
            if (await _processes.Get(await _instances.ProcessKey(instanceId)) != null)
            {
                return [];
            }

            var game = _paths.GameDirectory(instanceId);
            var files = new List<FileInfo>();
            var logs = Path.Combine(game, "logs");
            if (Directory.Exists(logs))
            {
                files.AddRange(new DirectoryInfo(logs).EnumerateFiles("*.log.gz")
                    .Where(file => file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-OldLogDays)));
            }

            var crashReports = Path.Combine(game, "crash-reports");
            if (Directory.Exists(crashReports))
            {
                files.AddRange(new DirectoryInfo(crashReports).EnumerateFiles()
                    .Where(file => file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-OldCrashDays)));
            }

            if (Directory.Exists(game))
            {
                files.AddRange(new DirectoryInfo(game).EnumerateFiles("hs_err_pid*.log")
                    .Where(file => file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-OldCrashDays)));
            }

            return files;
        }

        public async Task<long> CleanBackups(int keepDays = 30)
        {
            long freed = 0;
            foreach (var id in await _instances.Ids())
            {
                var directory = await _paths.InstanceBackups(id);
                if (!Directory.Exists(directory))
                {
                    continue;
                }

                var files = new DirectoryInfo(directory).EnumerateFiles("*.zip").OrderByDescending(file => file.CreationTimeUtc).ToList();
                var newestPerWorld = files.GroupBy(file => file.Name[..Math.Max(1, file.Name.LastIndexOf('-', Math.Max(0, file.Name.LastIndexOf('_'))))])
                    .Select(group => group.First().FullName).ToHashSet();
                foreach (var file in files.Where(file => file.CreationTimeUtc < DateTime.UtcNow.AddDays(-keepDays) && !newestPerWorld.Contains(file.FullName)))
                {
                    freed += file.Length;
                    file.Delete();
                }
            }
            return freed;
        }

        public async Task<long> CleanVersions(CancellationToken cancellationToken)
        {
            if (!Directory.Exists(_paths.Versions))
            {
                return 0;
            }

            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var instance in await _instances.LoadAll(cancellationToken))
            {
                used.Add(instance.Minecraft.Version);
                if (instance.Loader.Version is { } version)
                {
                    used.UnionWith(Directory.EnumerateDirectories(_paths.Versions).Select(Path.GetFileName).OfType<string>()
                        .Where(folderName => folderName.Contains(version) && folderName.Contains(instance.Minecraft.Version)));
                }
            }
            long freed = 0;
            foreach (var directory in Directory.EnumerateDirectories(_paths.Versions))
            {
                if (used.Contains(Path.GetFileName(directory)))
                {
                    continue;
                }

                freed += await _directoryHelper.Size(directory);
                Directory.Delete(directory, recursive: true);
            }
            return freed;
        }

        public async Task<long> CleanJava()
        {
            long freed = 0;
            foreach (var directory in Directory.Exists(_paths.Java) ? Directory.EnumerateDirectories(_paths.Java).ToList() : [])
            {
                freed += await _directoryHelper.Size(directory);
                try
                {
                    Directory.Delete(directory, recursive: true);
                }
                catch (IOException)
                {
                }
            }
            return freed;
        }

        public Task<long> CleanCache()
        {
            long freed = 0;
            foreach (var directory in new[] { _paths.ApiCache, _paths.DownloadCache, _paths.ServerIcons, _paths.Tmp })
            {
                if (!Directory.Exists(directory))
                {
                    continue;
                }

                foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    try
                    {
                        freed += file.Length;
                        file.Delete();
                    }
                    catch (IOException)
                    {
                    }
                }
            }
            return Task.FromResult(freed);
        }

        public Task<long> CleanLogs()
        {
            long freed = 0;
            foreach (var file in Directory.Exists(_paths.Logs) ? new DirectoryInfo(_paths.Logs).EnumerateFiles().ToList() : [])
            {
                if (file.Name == Path.GetFileName(_appLog.CurrentFile))
                {
                    continue;
                }

                freed += file.Length;
                file.Delete();
            }
            return Task.FromResult(freed);
        }
    }
}
