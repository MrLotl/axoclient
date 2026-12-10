using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;
using AxoClient.Diagnostics.Contract;
using AxoClient.Game.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Settings.Contract;

namespace AxoClient.Launch
{
    public sealed class CrashActions : ICrashActions
    {
        private readonly IInstanceManager _instances;
        private readonly IContentManager _content;
        private readonly IMinecraftInstaller _installer;
        private readonly IUpdateScanner _updates;
        private readonly ISettingsManager _settings;
        private readonly IStorageManager _storage;
        private readonly IPathGuard _pathGuard;
        private readonly ISystemInfo _systemInfo;
        private readonly IWorkingStates _workingStates;

        public CrashActions(
            IInstanceManager instances,
            IContentManager content,
            IMinecraftInstaller installer,
            IUpdateScanner updates,
            ISettingsManager settings,
            IStorageManager storage,
            IPathGuard pathGuard,
            ISystemInfo systemInfo,
            IWorkingStates workingStates)
        {
            _instances = instances;
            _content = content;
            _installer = installer;
            _updates = updates;
            _settings = settings;
            _storage = storage;
            _pathGuard = pathGuard;
            _systemInfo = systemInfo;
            _workingStates = workingStates;
        }

        public async Task Run(string instanceId, string action, string? file, JobContext job)
        {
            var instance = await _instances.Get(instanceId, job.Token);
            switch (action)
            {
                case "increaseRam":
                    {
                        var (total, _) = _systemInfo.Memory();
                        var current = instance.MemoryMb ?? _settings.Current.Defaults.MemoryMb;
                        var target = (int)Math.Min(current + 2048, Math.Max(2048, total * 7 / 10 / 512 * 512));
                        await _instances.Update(instanceId, new InstanceUpdate(MemoryMb: target), job.Token);
                        break;
                    }
                case "recommendedRam":
                    {
                        var document = await _content.Sync(instanceId, job.Token);
                        var (total, _) = _systemInfo.Memory();
                        await _instances.Update(instanceId,
                            new InstanceUpdate(MemoryMb: await _systemInfo.RecommendedMemoryMb(document.Mods.Count(mod => mod.Enabled), total)), job.Token);
                        break;
                    }
                case "javaAuto":
                    await _settings.Update(settings => { settings.Defaults.Java = "auto"; return Task.CompletedTask; });
                    break;
                case "repairInstance":
                case "repairGameFiles":
                    await repair(instanceId, job);
                    break;
                case "checkMods":
                    await _content.Change(instanceId, document => { document.CheckedAt = null; return Task.CompletedTask; }, job.Token);
                    break;
                case "disableMod":
                    await _content.SetEnabled(instanceId, ContentType.Mod, await requireFile(file), false, job.Token);
                    break;
                case "updateMod":
                    {
                        var found = await _updates.Scan(instanceId, job.Token);
                        var match = await found.ToAsyncEnumerable().Where(async (ContentUpdate contentUpdate, CancellationToken _) => contentUpdate.File == await requireFile(file)).ToListAsync();
                        if (match.Count == 0)
                        {
                            throw new AxoException("crash.noUpdate");
                        }

                        await _updates.Apply(instanceId, match, job);
                        break;
                    }
                case "keepNewest":
                    await _content.Change(instanceId, document => { document.CheckedAt = null; return Task.CompletedTask; }, job.Token);
                    break;
                case "disableShaders":
                    {
                        var document = await _content.Sync(instanceId, job.Token);
                        foreach (var shader in document.Shaderpacks.Where(shaderpack => shaderpack.Enabled))
                        {
                            await _content.SetEnabled(instanceId, ContentType.ShaderPack, shader.File, false, job.Token);
                        }
                        var iris = Path.Combine(await _instances.GameDirectory(instanceId), "config", "iris.properties");
                        if (File.Exists(iris))
                        {
                            var lines = (await File.ReadAllLinesAsync(iris, job.Token))
                                .Select(line => line.StartsWith("enableShaders=") ? "enableShaders=false" : line);
                            await File.WriteAllLinesAsync(iris, lines, job.Token);
                        }
                        break;
                    }
                case "resetConfig":
                    {
                        var configDirectory = Path.Combine(await _instances.GameDirectory(instanceId), "config");
                        var path = await _pathGuard.Combine(configDirectory, await requireFile(file));
                        if (File.Exists(path))
                        {
                            File.Move(path, path + $".axoclient-backup-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);
                        }

                        break;
                    }
                case "restoreWorking":
                    await _workingStates.Restore(instanceId, job);
                    break;
                case "undoWorking":
                    await _workingStates.Undo(instanceId, job);
                    break;
                case "rollbackMod":
                    await _content.Rollback(instanceId, ContentType.Mod, await requireFile(file), job.Token);
                    break;
                case "cleanCache":
                    {
                        await _storage.CleanCache();
                        await _storage.CleanLogs();
                        var root = Path.GetPathRoot(Path.GetFullPath(await _instances.GameDirectory(instanceId)));
                        if (root != null && new DriveInfo(root).AvailableFreeSpace < 1L << 30)
                        {
                            throw new AxoException("crash.diskStillFull");
                        }

                        break;
                    }
                default:
                    throw new AxoException("errors.invalidInput");
            }
        }

        private async Task repair(string instanceId, JobContext job)
        {
            var instance = await _instances.Get(instanceId, job.Token);
            var path = await _installer.PathFor(await _instances.GameDirectory(instanceId));
            await _installer.Install(path, instance.Minecraft.Version, instance.Loader.Type, instance.Loader.Version, job);
            await _content.Change(instanceId, async document =>
            {
                foreach (var entry in await Enum.GetValues<ContentType>().ToAsyncEnumerable().SelectMany<ContentType, ContentEntry>(async (ContentType item, CancellationToken _) => await document.ListOf(item)).ToListAsync())
                {
                    entry.Modified = null;
                }

                document.CheckedAt = null;
            }, job.Token);
        }

        private Task<string> requireFile(string? file) =>
            Task.FromResult(_pathGuard.IsSafeFileName(file) ? file! : throw new AxoException("errors.invalidFileName"));
    }
}
