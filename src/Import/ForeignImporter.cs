using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Import;
using AxoClient.DataModel.Instances;
using AxoClient.Game.Contract;
using AxoClient.Import.Contract;
using AxoClient.Instances.Contract;

namespace AxoClient.Import
{
    public sealed class ForeignImporter : IForeignImporter
    {
        private readonly IForeignScanner _scanner;
        private readonly IInstanceManager _instances;
        private readonly IContentManager _content;
        private readonly IAppLog _appLog;
        private readonly IGameVersionHelper _gameVersionHelper;
        private readonly HashSet<string> _skipped = new(StringComparer.OrdinalIgnoreCase)
        {
            "logs", "crash-reports", ".cache", "cache", "natives", "libraries", "versions", "assets", "runtime", "debug",
            ".fabric", ".mixin.out", "downloads", "profile.json", "minecraftinstance.json", "session.lock", "usercache.json",
            "usernamecache.json", "launcher_log.txt", "launcher_profiles.json", "launcher_accounts.json", "launcher_msa_credentials.bin",
            "instance.cfg", "mmc-pack.json", "icon.png", "manifest.json", "modlist.html"
        };

        private readonly string[] _sharedItems =
        [
            "saves", "resourcepacks", "shaderpacks", "screenshots", "options.txt", "optionsof.txt", "optionsshaders.txt", "servers.dat"
        ];

        public ForeignImporter(
            IForeignScanner scanner,
            IInstanceManager instances,
            IContentManager content,
            IAppLog appLog,
            IGameVersionHelper gameVersionHelper)
        {
            _scanner = scanner;
            _instances = instances;
            _content = content;
            _appLog = appLog;
            _gameVersionHelper = gameVersionHelper;
        }

        public async Task<IReadOnlyList<ForeignImportResult>> Import(IReadOnlyList<ForeignImportChoice> choices, JobContext job)
        {
            var results = new List<ForeignImportResult>();
            for (var index = 0; index < choices.Count; index++)
            {
                job.Token.ThrowIfCancellationRequested();
                var choice = choices[index];
                await job.Status("import.importing", ("name", choice.Name), ("index", index + 1), ("count", choices.Count));
                try
                {
                    results.Add(await importOne(choice, job.Sub((double)index / choices.Count, (double)(index + 1) / choices.Count)));
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    _appLog.Warn($"Import von \"{choice.Name}\" fehlgeschlagen", exception);
                    results.Add(new ForeignImportResult(choice.Name, null, [],
                        exception is AxoException axoException ? axoException.Text : new TextRef("errors.unexpected", ("detail", exception.GetType().Name))));
                }
            }
            await job.Report(1);
            return results;
        }

        private async Task<ForeignImportResult> importOne(ForeignImportChoice choice, JobContext job)
        {
            var source = await _scanner.Get(choice.Id) ?? throw new AxoException("import.problem.gone");
            if (source.Problem != null)
            {
                throw new AxoException(source.Problem.Code);
            }

            var version = choice.MinecraftVersion.Trim();
            var sameSetup = source.Loader == choice.Loader && source.MinecraftVersion == version;
            var loaderVersion = sameSetup && choice.Loader != LoaderType.Vanilla && await _gameVersionHelper.IsSafeVersion(source.LoaderVersion)
                ? source.LoaderVersion
                : null;
            var modsFit = choice.Parts.Mods && choice.Loader != LoaderType.Vanilla
                          && (source.Loader == null || source.Loader == choice.Loader)
                          && (source.MinecraftVersion == null || source.MinecraftVersion == version);

            var instance = await _instances.Create(new CreateInstanceRequest(choice.Name, version, choice.Loader, loaderVersion),
                OriginType.Import, job.Token);
            var notes = new List<TextRef>();
            try
            {
                var target = await _instances.GameDirectory(instance.Id);
                var parts = choice.Parts with { Mods = modsFit };
                await job.Status("import.copying", ("name", instance.Name));
                var failed = await Task.Run(async () => await copy(source, target, parts, job.Sub(0, 0.7)), job.Token);
                if (failed > 0)
                {
                    notes.Add(new TextRef("import.result.copyFailed", ("count", failed)));
                }
            }
            catch
            {
                await _instances.Delete(instance.Id);
                throw;
            }

            await _content.Sync(instance.Id, job.Token);
            if (modsFit && source.Mods > 0)
            {
                await job.Status("import.identifying");
                try
                {
                    await _content.IdentifyLocal(instance.Id, job.Token);
                }
                catch (Exception exception) when (exception is HttpRequestException or AxoException or TaskCanceledException && !job.Token.IsCancellationRequested)
                {
                    _appLog.Warn("Importierte Mods konnten nicht zugeordnet werden", exception);
                }
            }
            if (modsFit && source.ModrinthMods.Count > 0)
            {
                await installModrinthMods(instance.Id, source.ModrinthMods, job.Sub(0.7, 1), notes);
            }

            if (choice.Parts.Mods && !modsFit && source.Mods > 0)
            {
                notes.Add(choice.Loader == LoaderType.Vanilla
                    ? new TextRef("import.result.modsVanilla", ("count", source.Mods))
                    : new TextRef("import.result.modsMismatch", ("count", source.Mods),
                        ("loader", source.Loader?.ToString() ?? "?"), ("version", source.MinecraftVersion ?? "?")));
            }

            return new ForeignImportResult(instance.Name, instance.Id, notes, null);
        }

        private async Task installModrinthMods(string instanceId, List<ForeignModrinthMod> mods, JobContext job, List<TextRef> notes)
        {
            var failed = new List<string>();
            for (var index = 0; index < mods.Count; index++)
            {
                job.Token.ThrowIfCancellationRequested();
                var mod = mods[index];
                await job.Status("import.downloadingMods", ("index", index + 1), ("count", mods.Count));
                try
                {
                    var files = await _content.Install(instanceId, ContentType.Mod, new InstallRequest("modrinth", mod.ProjectId, mod.VersionId),
                        job.Sub((double)index / mods.Count, (double)(index + 1) / mods.Count));
                    if (!mod.Enabled && files.Count > 0)
                    {
                        await _content.SetEnabled(instanceId, ContentType.Mod, files[0], false, job.Token);
                    }
                }
                catch (Exception exception) when (exception is AxoException or HttpRequestException)
                {
                    failed.Add(mod.ProjectId);
                }
            }
            if (failed.Count > 0)
            {
                notes.Add(new TextRef("import.result.modrinthFailed", ("count", failed.Count)));
            }
        }

        private Task<string?> category(string name)
        {
            var lower = name.ToLowerInvariant();
            return Task.FromResult<string?>(lower switch
            {
                "saves" => "worlds",
                "resourcepacks" or "shaderpacks" or "texturepacks" => "packs",
                "screenshots" => "screenshots",
                "servers.dat" or "servers.dat_old" => "settings",
                _ when lower.StartsWith("options", StringComparison.Ordinal) && lower.EndsWith(".txt", StringComparison.Ordinal) => "settings",
                _ => "mods"
            });
        }

        private async Task<bool> wanted(string name, ForeignImportParts parts) => (await category(name)) switch
        {
            "worlds" => parts.Worlds,
            "packs" => parts.Packs,
            "screenshots" => parts.Screenshots,
            "settings" => parts.Settings,
            _ => parts.Mods
        };

        private async Task<int> copy(ForeignInstance source, string target, ForeignImportParts parts, JobContext job)
        {
            var failed = 0;
            var modsDirectory = source.ModsDir;
            if (source.Shared)
            {
                var items = await _sharedItems.ToAsyncEnumerable().Where(async (string item, CancellationToken _) => await wanted(item, parts)).ToListAsync();
                foreach (var directory in new[] { source.ExtraDataDir, source.GameDir }.OfType<string>())
                {
                    foreach (var item in items)
                    {
                        failed += await copyEntry(Path.Combine(directory, item), Path.Combine(target, item), job);
                    }
                }

                if (parts.Mods && modsDirectory != null)
                {
                    failed += source.ExtraModsDir != null
                        ? await copyModFiles(modsDirectory, Path.Combine(target, "mods"))
                        : await copyEntry(modsDirectory, Path.Combine(target, "mods"), job);
                    failed += await copyEntry(source.ExtraConfigDir ?? Path.Combine(source.GameDir, "config"), Path.Combine(target, "config"), job);
                }
                return failed;
            }

            var entries = Directory.EnumerateFileSystemEntries(source.GameDir).ToList();
            for (var index = 0; index < entries.Count; index++)
            {
                var name = Path.GetFileName(entries[index]);
                await job.Report((double)index / Math.Max(1, entries.Count));
                if (_skipped.Contains(name) || name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || !await wanted(name, parts)
                    || (name.Equals("mods", StringComparison.OrdinalIgnoreCase) && !source.GameDirMods))
                {
                    continue;
                }

                failed += await copyEntry(entries[index], Path.Combine(target, name), job);
            }
            if (parts.Mods && source.ExtraModsDir != null)
            {
                failed += await copyModFiles(source.ExtraModsDir, Path.Combine(target, "mods"));
                if (source.ExtraConfigDir != null)
                {
                    failed += await copyEntry(source.ExtraConfigDir, Path.Combine(target, "config"), job);
                }
            }
            return failed;
        }

        private async Task<int> copyModFiles(string from, string to)
        {
            if (!Directory.Exists(from))
            {
                return 0;
            }

            Directory.CreateDirectory(to);
            return await Directory.EnumerateFiles(from).Where(_scanner.IsModFile).ToAsyncEnumerable()
                .CountAsync(async (string file, CancellationToken _) => !await copyFile(file, Path.Combine(to, Path.GetFileName(file))));
        }

        private async Task<int> copyEntry(string from, string to, JobContext job)
        {
            job.Token.ThrowIfCancellationRequested();
            if (File.Exists(from))
            {
                return await copyFile(from, to) ? 0 : 1;
            }

            if (!Directory.Exists(from))
            {
                return 0;
            }

            var failed = 0;
            Directory.CreateDirectory(to);
            foreach (var file in Directory.EnumerateFiles(from))
            {
                if (!Path.GetFileName(file).Equals("session.lock", StringComparison.OrdinalIgnoreCase) && !await copyFile(file, Path.Combine(to, Path.GetFileName(file))))
                {
                    failed++;
                }
            }
            foreach (var directory in Directory.EnumerateDirectories(from).Where(directory => new DirectoryInfo(directory).LinkTarget == null))
            {
                failed += await copyEntry(directory, Path.Combine(to, Path.GetFileName(directory)), job);
            }

            return failed;
        }

        private async Task<bool> copyFile(string from, string to)
        {
            try
            {
                if (File.Exists(to))
                {
                    return true;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                using var input = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var output = new FileStream(to, FileMode.CreateNew, FileAccess.Write);
                await input.CopyToAsync(output);
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _appLog.Warn($"Beim Import nicht kopierbar: {Path.GetFileName(from)}", exception);
                return false;
            }
        }
    }
}
