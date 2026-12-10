using System.IO.Compression;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.Instances.Contract;

namespace AxoClient.Content
{
    public sealed class WorkingStates : IWorkingStates
    {
        private const string StateSlot = "state";
        private const string UndoSlot = "undo";

        private const long MaxConfigFileBytes = 8L * 1024 * 1024;
        private const long MaxConfigBytes = 64L * 1024 * 1024;

        private readonly AppPaths _paths;
        private readonly IInstanceManager _instances;
        private readonly IContentManager _content;
        private readonly IJsonStoreFactory _jsonStoreFactory;
        private readonly ITextHelper _textHelper;
        private readonly IProcessRunner _processes;
        private readonly IAppLog _appLog;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public WorkingStates(AppPaths paths, IInstanceManager instances, IContentManager content, IJsonStoreFactory jsonStoreFactory,
            ITextHelper textHelper, IProcessRunner processes, IAppLog appLog)
        {
            _paths = paths;
            _instances = instances;
            _content = content;
            _jsonStoreFactory = jsonStoreFactory;
            _textHelper = textHelper;
            _processes = processes;
            _appLog = appLog;
        }

        private Task<string> root(string instanceId) => Task.FromResult(Path.Combine(_paths.Instance(_textHelper.RequireId(instanceId)), "working"));

        private async Task<string> stateFile(string instanceId, string slot) => Path.Combine(await root(instanceId), slot + ".json");

        private async Task<string> configZip(string instanceId, string slot) => Path.Combine(await root(instanceId), slot + "-config.zip");

        private async Task<string> blobs(string instanceId) => Path.Combine(await root(instanceId), "files");

        public async Task Save(string instanceId, CancellationToken cancellationToken = default)
        {
            await _lock.WaitAsync(cancellationToken);
            try
            {
                await capture(instanceId, StateSlot, cancellationToken);
                await collectGarbage(instanceId, cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<WorkingStateInfo?> Info(string instanceId, CancellationToken cancellationToken = default)
        {
            var state = await load(instanceId, StateSlot, cancellationToken);
            if (state == null)
            {
                return null;
            }

            var undo = await load(instanceId, UndoSlot, cancellationToken);
            var document = await _content.Sync(instanceId, cancellationToken);
            var (added, removed, changed) = await Compare(await document.Mods.ToAsyncEnumerable().Where(async (ContentEntry item, CancellationToken _) => await isOwnMod(item)).ToListAsync(), state.Mods);
            return new WorkingStateInfo(state.SavedAt, added.Count + removed.Count + changed.Count > 0, added, removed, changed, undo?.SavedAt);
        }

        public async Task Restore(string instanceId, JobContext job)
        {
            await _lock.WaitAsync(job.Token);
            try
            {
                await requireStopped(instanceId);
                var state = await load(instanceId, StateSlot, job.Token) ?? throw new AxoException("working.none");
                await job.Status("working.saving");
                await capture(instanceId, UndoSlot, job.Token);
                await job.Status("working.restoring");
                await apply(instanceId, state, StateSlot, job.Token);
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task Undo(string instanceId, JobContext job)
        {
            await _lock.WaitAsync(job.Token);
            try
            {
                await requireStopped(instanceId);
                var undo = await load(instanceId, UndoSlot, job.Token) ?? throw new AxoException("working.none");
                await job.Status("working.restoring");
                await apply(instanceId, undo, UndoSlot, job.Token);
                File.Delete(await stateFile(instanceId, UndoSlot));
                File.Delete(await configZip(instanceId, UndoSlot));
                await collectGarbage(instanceId, job.Token);
            }
            finally
            {
                _lock.Release();
            }
        }

        internal Task<(List<string> Added, List<string> Removed, List<string> Changed)> Compare(IReadOnlyList<ContentEntry> current, IReadOnlyList<ContentEntry> saved)
        {
            var then = saved.GroupBy(entry => entry.File, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var now = current.GroupBy(entry => entry.File, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var added = now.Values.Where(entry => !then.ContainsKey(entry.File)).Select(entry => entry.Name).ToList();
            var removed = then.Values.Where(entry => !now.ContainsKey(entry.File)).Select(entry => entry.Name).ToList();
            var changed = now.Values.Where(entry => then.TryGetValue(entry.File, out var old)
                                                    && (old.Enabled != entry.Enabled || old.Hashes.Sha1 != null && entry.Hashes.Sha1 != null && old.Hashes.Sha1 != entry.Hashes.Sha1))
                .Select(entry => entry.Name).ToList();
            foreach (var entry in now.Values.Where(entry => entry.ProjectId != null && !then.ContainsKey(entry.File)).ToList())
            {
                var old = then.Values.FirstOrDefault(candidate => candidate.ProjectId == entry.ProjectId && !now.ContainsKey(candidate.File));
                if (old != null)
                {
                    added.Remove(entry.Name);
                    removed.Remove(old.Name);
                    changed.Add(entry.Name);
                }
            }

            return Task.FromResult<(List<string> Added, List<string> Removed, List<string> Changed)>((added, removed, changed));
        }

        private Task<bool> isOwnMod(ContentEntry entry) => Task.FromResult(entry.Source != ContentSource.AxoClient);

        private async Task requireStopped(string instanceId)
        {
            if (await _processes.Get(await _instances.ProcessKey(instanceId)) != null)
            {
                throw new AxoException("instances.running");
            }
        }

        private async Task<WorkingState?> load(string instanceId, string slot, CancellationToken cancellationToken) =>
            File.Exists(await stateFile(instanceId, slot))
                ? await _jsonStoreFactory.Create<WorkingState>(_paths.Fs, await stateFile(instanceId, slot)).Load(cancellationToken)
                : null;

        private async Task capture(string instanceId, string slot, CancellationToken cancellationToken)
        {
            var document = await _content.Sync(instanceId, cancellationToken);
            var folder = await _content.Folder(instanceId, ContentType.Mod);
            var store = await blobs(instanceId);
            Directory.CreateDirectory(store);
            var mods = new List<ContentEntry>();
            foreach (var mod in await document.Mods.ToAsyncEnumerable().Where(async (ContentEntry item, CancellationToken _) => await isOwnMod(item)).ToListAsync())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = Path.Combine(folder, mod.DiskName);
                if (!File.Exists(path))
                {
                    continue;
                }

                var sha1 = mod.Hashes.Sha1;
                if (sha1 == null)
                {
                    await using var stream = File.OpenRead(path);
                    sha1 = await _textHelper.Sha1Hex(stream);
                }

                var blob = Path.Combine(store, sha1 + ".jar");
                if (!File.Exists(blob))
                {
                    File.Copy(path, blob + ".tmp", overwrite: true);
                    File.Move(blob + ".tmp", blob, overwrite: true);
                }

                var copy = await clone(mod);
                copy.Hashes = new ContentHashes(sha1, mod.Hashes.Sha512);
                mods.Add(copy);
            }

            var hasConfig = await writeConfig(instanceId, slot);
            await _jsonStoreFactory.Create<WorkingState>(_paths.Fs, await stateFile(instanceId, slot))
                .Save(new WorkingState { SavedAt = DateTimeOffset.Now, Mods = mods, HasConfig = hasConfig }, cancellationToken);
        }

        private async Task<bool> writeConfig(string instanceId, string slot)
        {
            var configDirectory = Path.Combine(await _instances.GameDirectory(instanceId), "config");
            var target = await configZip(instanceId, slot);
            if (!Directory.Exists(configDirectory))
            {
                File.Delete(target);
                return false;
            }

            var temporary = target + ".tmp";
            long total = 0;
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                foreach (var file in new DirectoryInfo(configDirectory).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    if (file.Length > MaxConfigFileBytes || total + file.Length > MaxConfigBytes)
                    {
                        continue;
                    }

                    total += file.Length;
                    try
                    {
                        archive.CreateEntryFromFile(file.FullName, Path.GetRelativePath(configDirectory, file.FullName).Replace('\\', '/'));
                    }
                    catch (IOException exception)
                    {
                        _appLog.Warn($"Config-Datei nicht gesichert: {file.Name}", exception);
                    }
                }
            }

            File.Move(temporary, target, overwrite: true);
            return true;
        }

        private async Task apply(string instanceId, WorkingState state, string slot, CancellationToken cancellationToken)
        {
            var folder = await _content.Folder(instanceId, ContentType.Mod);
            var store = await blobs(instanceId);
            foreach (var mod in state.Mods)
            {
                if (!File.Exists(Path.Combine(store, mod.Hashes.Sha1 + ".jar")))
                {
                    throw new AxoException("working.missingFile", new() { ["name"] = mod.Name });
                }
            }

            var document = await _content.Sync(instanceId, cancellationToken);
            var wanted = state.Mods.GroupBy(entry => entry.File, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var mod in await document.Mods.ToAsyncEnumerable().Where(async (ContentEntry item, CancellationToken _) => await isOwnMod(item)).ToListAsync())
                {
                    if (!wanted.TryGetValue(mod.File, out var keep) || keep.Hashes.Sha1 != mod.Hashes.Sha1)
                    {
                        File.Delete(Path.Combine(folder, mod.File));
                        File.Delete(Path.Combine(folder, mod.File + ".disabled"));
                    }
                }

                foreach (var mod in state.Mods)
                {
                    var target = Path.Combine(folder, mod.DiskName);
                    var other = Path.Combine(folder, mod.Enabled ? mod.File + ".disabled" : mod.File);
                    if (File.Exists(other))
                    {
                        File.Move(other, target, overwrite: true);
                    }

                    if (!File.Exists(target))
                    {
                        File.Copy(Path.Combine(store, mod.Hashes.Sha1 + ".jar"), target);
                    }
                }

                if (state.HasConfig && File.Exists(await configZip(instanceId, slot)))
                {
                    var configDirectory = Path.Combine(await _instances.GameDirectory(instanceId), "config");
                    if (Directory.Exists(configDirectory))
                    {
                        Directory.Delete(configDirectory, recursive: true);
                    }

                    ZipFile.ExtractToDirectory(await configZip(instanceId, slot), configDirectory);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new AxoException("working.fileInUse", null, exception);
            }

            await _content.Change(instanceId, async content =>
            {
                var launcherMods = await content.Mods.ToAsyncEnumerable().Where(async (ContentEntry entry, CancellationToken _) => !await isOwnMod(entry)).ToListAsync();
                content.Mods = [.. launcherMods, .. await state.Mods.ToAsyncEnumerable().Select(async (ContentEntry entry, CancellationToken _) =>
                {
                    var copy = await clone(entry);
                    copy.Modified = null;
                    return copy;
                }).ToListAsync()];
                content.CheckedAt = null;
            }, cancellationToken);
            await _content.Sync(instanceId, cancellationToken);
        }

        private async Task collectGarbage(string instanceId, CancellationToken cancellationToken)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var slot in new[] { StateSlot, UndoSlot })
            {
                if (await load(instanceId, slot, cancellationToken) is { } state)
                {
                    used.UnionWith(state.Mods.Select(mod => mod.Hashes.Sha1 + ".jar"));
                }
            }

            var store = await blobs(instanceId);
            foreach (var file in Directory.Exists(store) ? Directory.EnumerateFiles(store).ToList() : [])
            {
                if (!used.Contains(Path.GetFileName(file)))
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch (IOException)
                    {
                    }
                }
            }
        }

        private Task<ContentEntry> clone(ContentEntry entry) => Task.FromResult<ContentEntry>(new()
        {
            File = entry.File,
            Name = entry.Name,
            Version = entry.Version,
            Enabled = entry.Enabled,
            Source = entry.Source,
            ProjectId = entry.ProjectId,
            VersionId = entry.VersionId,
            Hashes = entry.Hashes,
            Size = entry.Size,
            Dependencies = [.. entry.Dependencies],
            MetaFormat = entry.MetaFormat,
            AddedAt = entry.AddedAt,
            Modified = entry.Modified,
            Meta = entry.Meta,
            IconUrl = entry.IconUrl,
            Author = entry.Author
        });
    }
}
