using System.IO.Compression;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.Instances.Contract;

namespace AxoClient.Content
{
    /// <summary>
    /// Merkt sich nach jeder Sitzung ohne Absturz die Mods (samt aktiv/deaktiviert) und den Config-Ordner einer Instanz. Nach
    /// einem Absturz geht es mit einem Klick dorthin zurück; der Stand davor bleibt als "Rückgängig" erhalten. Jars werden nach
    /// SHA-1 nur einmal abgelegt, auch wenn beide Stände sie enthalten.
    /// </summary>
    public sealed class WorkingStates : IWorkingStates
    {
        private const string StateSlot = "state";
        private const string UndoSlot = "undo";

        /// <summary>Einzelne Config-Dateien darüber (Caches, Karten) werden nicht gesichert.</summary>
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

        private string root(string instanceId) => Path.Combine(_paths.Instance(_textHelper.RequireId(instanceId)), "working");

        private string stateFile(string instanceId, string slot) => Path.Combine(root(instanceId), slot + ".json");

        private string configZip(string instanceId, string slot) => Path.Combine(root(instanceId), slot + "-config.zip");

        private string blobs(string instanceId) => Path.Combine(root(instanceId), "files");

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
            var (added, removed, changed) = Compare(document.Mods.Where(isOwnMod).ToList(), state.Mods);
            return new WorkingStateInfo(state.SavedAt, added.Count + removed.Count + changed.Count > 0, added, removed, changed, undo?.SavedAt);
        }

        public async Task Restore(string instanceId, JobContext job)
        {
            await _lock.WaitAsync(job.Token);
            try
            {
                requireStopped(instanceId);
                var state = await load(instanceId, StateSlot, job.Token) ?? throw new AxoException("working.none");
                job.Status("working.saving");
                await capture(instanceId, UndoSlot, job.Token);
                job.Status("working.restoring");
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
                requireStopped(instanceId);
                var undo = await load(instanceId, UndoSlot, job.Token) ?? throw new AxoException("working.none");
                job.Status("working.restoring");
                await apply(instanceId, undo, UndoSlot, job.Token);
                File.Delete(stateFile(instanceId, UndoSlot));
                File.Delete(configZip(instanceId, UndoSlot));
                await collectGarbage(instanceId, job.Token);
            }
            finally
            {
                _lock.Release();
            }
        }

        /// <summary>(neu, entfernt, geändert) gegenüber dem gemerkten Stand, jeweils mit Namen. Geändert: andere Datei oder an/aus.</summary>
        internal (List<string> Added, List<string> Removed, List<string> Changed) Compare(IReadOnlyList<ContentEntry> current, IReadOnlyList<ContentEntry> saved)
        {
            var then = saved.GroupBy(entry => entry.File, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var now = current.GroupBy(entry => entry.File, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var added = now.Values.Where(entry => !then.ContainsKey(entry.File)).Select(entry => entry.Name).ToList();
            var removed = then.Values.Where(entry => !now.ContainsKey(entry.File)).Select(entry => entry.Name).ToList();
            var changed = now.Values.Where(entry => then.TryGetValue(entry.File, out var old)
                                                    && (old.Enabled != entry.Enabled || old.Hashes.Sha1 != null && entry.Hashes.Sha1 != null && old.Hashes.Sha1 != entry.Hashes.Sha1))
                .Select(entry => entry.Name).ToList();
            // Update mit neuem Dateinamen: gleiche Mod (Projekt) einmal als geändert statt neu und entfernt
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

            return (added, removed, changed);
        }

        private bool isOwnMod(ContentEntry entry) => entry.Source != ContentSource.AxoClient;

        private void requireStopped(string instanceId)
        {
            if (_processes.Get(_instances.ProcessKey(instanceId)) != null)
            {
                throw new AxoException("instances.running");
            }
        }

        private async Task<WorkingState?> load(string instanceId, string slot, CancellationToken cancellationToken) =>
            File.Exists(stateFile(instanceId, slot))
                ? await _jsonStoreFactory.Create<WorkingState>(_paths.Fs, stateFile(instanceId, slot)).Load(cancellationToken)
                : null;

        /// <summary>Jetzigen Stand in einen Platz schreiben: fehlende Jars ablegen, Config zippen, Liste speichern.</summary>
        private async Task capture(string instanceId, string slot, CancellationToken cancellationToken)
        {
            var document = await _content.Sync(instanceId, cancellationToken);
            var folder = _content.Folder(instanceId, ContentType.Mod);
            var store = blobs(instanceId);
            Directory.CreateDirectory(store);
            var mods = new List<ContentEntry>();
            foreach (var mod in document.Mods.Where(isOwnMod))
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
                    sha1 = _textHelper.Sha1Hex(stream);
                }

                var blob = Path.Combine(store, sha1 + ".jar");
                if (!File.Exists(blob))
                {
                    File.Copy(path, blob + ".tmp", overwrite: true);
                    File.Move(blob + ".tmp", blob, overwrite: true);
                }

                var copy = clone(mod);
                copy.Hashes = new ContentHashes(sha1, mod.Hashes.Sha512);
                mods.Add(copy);
            }

            var hasConfig = writeConfig(instanceId, slot);
            await _jsonStoreFactory.Create<WorkingState>(_paths.Fs, stateFile(instanceId, slot))
                .Save(new WorkingState { SavedAt = DateTimeOffset.Now, Mods = mods, HasConfig = hasConfig }, cancellationToken);
        }

        /// <summary>Config-Ordner der Instanz als ZIP; große Einzeldateien bleiben draußen.</summary>
        private bool writeConfig(string instanceId, string slot)
        {
            var configDirectory = Path.Combine(_instances.GameDirectory(instanceId), "config");
            var target = configZip(instanceId, slot);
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

        /// <summary>Mods-Ordner, Config und content.json auf einen gemerkten Stand bringen.</summary>
        private async Task apply(string instanceId, WorkingState state, string slot, CancellationToken cancellationToken)
        {
            var folder = _content.Folder(instanceId, ContentType.Mod);
            var store = blobs(instanceId);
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
                foreach (var mod in document.Mods.Where(isOwnMod))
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

                if (state.HasConfig && File.Exists(configZip(instanceId, slot)))
                {
                    var configDirectory = Path.Combine(_instances.GameDirectory(instanceId), "config");
                    if (Directory.Exists(configDirectory))
                    {
                        Directory.Delete(configDirectory, recursive: true);
                    }

                    ZipFile.ExtractToDirectory(configZip(instanceId, slot), configDirectory);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new AxoException("working.fileInUse", null, exception);
            }

            await _content.Change(instanceId, content =>
            {
                var launcherMods = content.Mods.Where(entry => !isOwnMod(entry)).ToList();
                content.Mods = [.. launcherMods, .. state.Mods.Select(entry =>
                {
                    var copy = clone(entry);
                    copy.Modified = null;
                    return copy;
                })];
                content.CheckedAt = null;
            }, cancellationToken);
            await _content.Sync(instanceId, cancellationToken);
        }

        /// <summary>Abgelegte Jars löschen, auf die kein Stand mehr verweist.</summary>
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

            var store = blobs(instanceId);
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
                        // beim nächsten Mal
                    }
                }
            }
        }

        private ContentEntry clone(ContentEntry entry) => new()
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
        };
    }
}
