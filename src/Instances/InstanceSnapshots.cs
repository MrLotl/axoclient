using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Instances;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
    public sealed partial class InstanceSnapshots : IInstanceSnapshots
    {
        private const string ManifestName = "axoclient-snapshot.json";
        private const int KeepAutomatic = 5;

        private readonly AppPaths _paths;
        private readonly IInstanceManager _instances;
        private readonly IContentManager _content;
        private readonly IProcessRunner _processes;
        private readonly IPathGuard _pathGuard;
        private readonly ITextHelper _textHelper;
        private readonly IJsonHelper _jsonHelper;
        private readonly IEventHub _events;
        private readonly SemaphoreSlim _lock = new(1, 1);

        private sealed record Manifest(string Label, string? Reason, DateTimeOffset CreatedAt, string Minecraft, string Loader, int ModCount);

        public InstanceSnapshots(
            AppPaths paths,
            IInstanceManager instances,
            IContentManager content,
            IProcessRunner processes,
            IPathGuard pathGuard,
            ITextHelper textHelper,
            IJsonHelper jsonHelper,
            IEventHub events)
        {
            _paths = paths;
            _instances = instances;
            _content = content;
            _processes = processes;
            _pathGuard = pathGuard;
            _textHelper = textHelper;
            _jsonHelper = jsonHelper;
            _events = events;
        }

        private string folder(string instanceId) => Path.Combine(_paths.Instance(_textHelper.RequireId(instanceId)), "snapshots");

        // Was zu einem Stand gehört: instance.json, content.json und der Spielordner ohne Welten, Screenshots und Logs.
        private async Task<List<string>> includedFiles(string instanceId)
        {
            var root = _paths.Instance(instanceId);
            var result = new List<string>();
            foreach (var name in new[] { "instance.json", "content.json" })
            {
                if (File.Exists(Path.Combine(root, name)))
                {
                    result.Add(name);
                }
            }

            var game = Path.Combine(root, "minecraft");
            if (!Directory.Exists(game))
            {
                return result;
            }

            foreach (var file in Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(game, file).Replace('\\', '/');
                var first = relative.Split('/')[0];
                if (first is "saves" or "screenshots" or "backups" || await _instances.IsTransient(relative))
                {
                    continue;
                }
                result.Add("minecraft/" + relative);
            }
            return result;
        }

        public async Task<IReadOnlyList<SnapshotInfo>> List(string instanceId, CancellationToken cancellationToken = default)
        {
            var directory = folder(instanceId);
            if (!Directory.Exists(directory))
            {
                return [];
            }

            var result = new List<SnapshotInfo>();
            foreach (var path in Directory.EnumerateFiles(directory, "*.zip"))
            {
                try
                {
                    using var zip = ZipFile.OpenRead(path);
                    var entry = zip.GetEntry(ManifestName);
                    if (entry == null)
                    {
                        continue;
                    }

                    await using var stream = entry.Open();
                    var manifest = await JsonSerializer.DeserializeAsync<Manifest>(stream, _jsonHelper.Options, cancellationToken);
                    if (manifest != null)
                    {
                        result.Add(new SnapshotInfo(Path.GetFileName(path), manifest.Label, manifest.Reason, manifest.CreatedAt,
                            new FileInfo(path).Length, manifest.Minecraft, manifest.Loader, manifest.ModCount));
                    }
                }
                catch (Exception exception) when (exception is InvalidDataException or JsonException or IOException)
                {
                }
            }
            return result.OrderByDescending(snapshot => snapshot.CreatedAt).ToList();
        }

        public async Task<SnapshotInfo> Create(string instanceId, string? label, string? reason, JobContext job)
        {
            await _lock.WaitAsync(job.Token);
            try
            {
                return await create(instanceId, label, reason, job);
            }
            finally
            {
                _lock.Release();
            }
        }

        private async Task<SnapshotInfo> create(string instanceId, string? label, string? reason, JobContext job)
        {
            var instance = await _instances.Get(instanceId, job.Token);
            var root = _paths.Instance(instanceId);
            var files = await Task.Run(() => includedFiles(instanceId), job.Token);
            var manifest = new Manifest(
                await _textHelper.Clean(label, 60),
                reason is null ? null : await _textHelper.Clean(reason, 20),
                DateTimeOffset.Now,
                instance.Minecraft.Version,
                instance.Loader.Type.ToString().ToLowerInvariant(),
                files.Count(file => file.StartsWith("minecraft/mods/") && file.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)));

            var directory = folder(instanceId);
            Directory.CreateDirectory(directory);
            var stamp = manifest.CreatedAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var name = $"{stamp}{(reason != null ? "-auto" : "")}.zip";
            for (var suffix = 2; File.Exists(Path.Combine(directory, name)); suffix++)
            {
                name = $"{stamp}-{suffix}{(reason != null ? "-auto" : "")}.zip";
            }

            var target = Path.Combine(directory, name);
            var temporary = target + ".tmp";
            try
            {
                await using (var stream = File.Create(temporary))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    var manifestEntry = zip.CreateEntry(ManifestName);
                    await using (var writer = manifestEntry.Open())
                    {
                        await JsonSerializer.SerializeAsync(writer, manifest, _jsonHelper.Options, job.Token);
                    }

                    for (var index = 0; index < files.Count; index++)
                    {
                        job.Token.ThrowIfCancellationRequested();
                        var entry = zip.CreateEntry(files[index], CompressionLevel.Fastest);
                        await using var source = new FileStream(Path.Combine(root, files[index]), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        await using var output = entry.Open();
                        await source.CopyToAsync(output, job.Token);
                        await job.Report((double)(index + 1) / files.Count);
                    }
                }
                File.Move(temporary, target, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }

            if (reason != null)
            {
                prune(directory);
            }
            _events.Publish("snapshots.changed", new { instanceId });
            return new SnapshotInfo(name, manifest.Label, manifest.Reason, manifest.CreatedAt, new FileInfo(target).Length, manifest.Minecraft, manifest.Loader, manifest.ModCount);
        }

        private static void prune(string directory)
        {
            foreach (var old in Directory.EnumerateFiles(directory, "*-auto.zip").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Skip(KeepAutomatic))
            {
                File.Delete(old);
            }
        }

        private string requireFile(string instanceId, string file)
        {
            var name = Path.GetFileName(file);
            var path = snapshotName().IsMatch(name) ? _pathGuard.SafeCombine(folder(instanceId), name) : null;
            return path != null && File.Exists(path) ? path : throw new AxoException("instance.snapshots.notFound");
        }

        public async Task Restore(string instanceId, string file, JobContext job)
        {
            if (await _processes.Get(await _instances.ProcessKey(instanceId)) != null)
            {
                throw new AxoException("instances.running");
            }

            var path = requireFile(instanceId, file);
            await _lock.WaitAsync(job.Token);
            try
            {
                // Erst den jetzigen Stand sichern, damit sich auch das Wiederherstellen rückgängig machen lässt.
                await job.Status("instance.snapshots.savingCurrent");
                await create(instanceId, null, "restore", job.Sub(0, 0.4));

                await job.Status("instance.snapshots.restoring");
                var root = _paths.Instance(instanceId);
                var current = await _instances.Get(instanceId, job.Token);
                using var zip = ZipFile.OpenRead(path);
                Instance? saved = null;
                var instanceEntry = zip.GetEntry("instance.json");
                if (instanceEntry != null)
                {
                    await using var stream = instanceEntry.Open();
                    saved = await JsonSerializer.DeserializeAsync<Instance>(stream, _jsonHelper.Options, job.Token);
                }

                foreach (var existing in await includedFiles(instanceId))
                {
                    if (existing != "instance.json")
                    {
                        File.Delete(Path.Combine(root, existing));
                    }
                }

                var entries = zip.Entries.Where(entry => !entry.FullName.EndsWith('/') && entry.FullName is not (ManifestName or "instance.json")).ToList();
                for (var index = 0; index < entries.Count; index++)
                {
                    job.Token.ThrowIfCancellationRequested();
                    var target = await _pathGuard.Combine(root, entries[index].FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    await using var from = entries[index].Open();
                    await using var to = File.Create(target);
                    await from.CopyToAsync(to, job.Token);
                    await job.Report(0.4 + 0.55 * (index + 1) / entries.Count);
                }

                // Name, Bilder und Spielzeit bleiben, Version, Loader und Mod-Schutz kommen aus dem Stand.
                if (saved != null)
                {
                    current.Minecraft = saved.Minecraft;
                    current.Loader = saved.Loader;
                    current.ModLock = saved.ModLock;
                    current.AxoMod = saved.AxoMod;
                    current.JavaArgs = saved.JavaArgs;
                    current.MemoryMb = saved.MemoryMb;
                    await _instances.Save(current, job.Token);
                }
                await _content.Sync(instanceId, job.Token);
                await job.Report(1);
            }
            finally
            {
                _lock.Release();
            }
            _events.Publish("instances.changed");
            _events.Publish("snapshots.changed", new { instanceId });
        }

        public async Task Delete(string instanceId, string file, CancellationToken cancellationToken = default)
        {
            var path = requireFile(instanceId, file);
            await _lock.WaitAsync(cancellationToken);
            try
            {
                File.Delete(path);
            }
            finally
            {
                _lock.Release();
            }
            _events.Publish("snapshots.changed", new { instanceId });
        }

        [GeneratedRegex(@"^\d{8}-\d{6}(-\d+)?(-auto)?\.zip$")]
        private static partial Regex snapshotName();
    }
}
