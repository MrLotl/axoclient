using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Launch;
using AxoClient.Game.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;

namespace AxoClient.Launch.Checks
{
    public sealed class CompatibilityCheck : LaunchCheck
    {
        private readonly IContentManager _content;
        private readonly IContentProviders _providers;
        private readonly ITextHelper _textHelper;
        private readonly IAppLog _appLog;
        private readonly ILoaderNames _loaderNames;
        private readonly IVersionRange _versionRange;
        private readonly IModMetadataReader _modMetadataReader;
        private readonly IModCompatibility _modCompatibility;
        private readonly ILoaderManager? _loaders;
        private readonly IInstanceManager? _instances;
        private readonly HashSet<string> _builtin = new(StringComparer.OrdinalIgnoreCase)
        {
            "minecraft", "java", "fabricloader", "fabric-loader", "quilt_loader", "forge", "neoforge", "fml", "mixinextras"
        };

        public CompatibilityCheck(
            IContentManager content,
            IContentProviders providers,
            ITextHelper textHelper,
            IAppLog appLog,
            ILoaderNames loaderNames,
            IVersionRange versionRange,
            IModMetadataReader modMetadataReader,
            IModCompatibility modCompatibility,
            ILoaderManager? loaders = null,
            IInstanceManager? instances = null)
        {
            _content = content;
            _providers = providers;
            _textHelper = textHelper;
            _appLog = appLog;
            _loaderNames = loaderNames;
            _versionRange = versionRange;
            _modMetadataReader = modMetadataReader;
            _modCompatibility = modCompatibility;
            _loaders = loaders;
            _instances = instances;
        }

        public override string Id => "compat";
        public override LaunchPhase Phase => LaunchPhase.Compatibility;

        public override async Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken)
        {
            if (!context.ContentChanged && !context.Settings.Game.CheckModsOnLaunch)
            {
                return [await Ok()];
            }

            var results = new List<CheckResult>();
            var instance = context.Instance;
            var loader = instance.Loader.Type;
            var minecraftVersion = instance.Minecraft.Version;
            await useLoaderVariants(context, loader, minecraftVersion);
            var mods = context.Content.Mods.Where(mod => mod.Enabled && mod.Source != ContentSource.AxoClient).ToList();
            var provided = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in mods.Where(mod => mod.Meta != null))
            {
                if (mod.Meta!.ModId != null)
                {
                    provided.Add(mod.Meta.ModId);
                }

                provided.UnionWith(mod.Meta.Provides);
            }
            var installedProjects = context.Content.Mods.Where(mod => mod.ProjectId != null).Select(mod => mod.ProjectId!).ToHashSet();
            var disabledProviders = new Dictionary<string, ContentEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in context.Content.Mods.Where(mod => !mod.Enabled && mod.Meta != null && mod.Source != ContentSource.AxoClient))
            {
                foreach (var id in mod.Meta!.ModId is { } own ? mod.Meta.Provides.Prepend(own) : mod.Meta.Provides)
                {
                    disabledProviders.TryAdd(id, mod);
                }
            }

            var hasFabricApi = provided.Contains("fabric-api") || provided.Contains("fabric");
            var missing = new List<(ContentEntry Mod, string Dependency)>();

            foreach (var mod in mods)
            {
                var meta = mod.Meta;
                var key = $"{mod.Meta?.ModId ?? mod.File}@{(mod.Hashes.Sha1 ?? "")[..Math.Min(8, mod.Hashes.Sha1?.Length ?? 0)]}";

                if (meta is { Loaders.Count: > 0 } && loader != LoaderType.Vanilla && !await _modCompatibility.LoaderFits(meta.Loaders, loader, minecraftVersion))
                {
                    results.Add(new CheckResult(Id, Severity.Blocker, new TextRef("pipeline.compat.wrongLoader", ("name", mod.Name),
                            ("modLoader", await loaderLabel(meta.Loaders[0])), ("loader", await _loaderNames.Display(loader))),
                        [await DisableAction(_content, ContentType.Mod, mod.File)], Key: $"wrong-loader:{key}"));
                    continue;
                }

                if (meta?.MinecraftRange is { } range && !await _versionRange.SatisfiesLoosely(minecraftVersion, range))
                {
                    var actions = new List<CheckAction>();
                    if (mod.ProjectId != null && mod.Source is ContentSource.Modrinth or ContentSource.CurseForge)
                    {
                        actions.Add(new CheckAction("installMatching", new TextRef("pipeline.action.installMatching"),
                            (launchContext, job) => _content.Install(launchContext.Instance.Id, ContentType.Mod,
                                new InstallRequest(mod.Source == ContentSource.CurseForge ? "curseforge" : "modrinth", mod.ProjectId!), job), true));
                    }

                    actions.Add(await DisableAction(_content, ContentType.Mod, mod.File));
                    results.Add(new CheckResult(Id, Severity.Warning, new TextRef("pipeline.compat.wrongVersion", ("name", mod.Name),
                        ("range", await _textHelper.Clean(range, 40)), ("version", minecraftVersion)), actions, Key: $"version-mismatch:{key}"));
                }

                if (meta?.LoaderRange is { } loaderRange && instance.Loader.Version is { } loaderVersion
                                                          && !_versionRange.Satisfies(await stripMinecraftPrefix(loaderVersion, minecraftVersion), loaderRange))
                {
                    results.Add(new CheckResult(Id, Severity.Warning, new TextRef("pipeline.compat.loaderTooOld", ("name", mod.Name),
                            ("loader", await _loaderNames.Display(loader))),
                        [new CheckAction("updateLoader", new TextRef("pipeline.action.updateLoader"), updateLoader, true)],
                        Key: $"loader-old:{key}"));
                }

                foreach (var other in meta?.Breaks.Where(id => hits(mods, provided, id, meta.BreakRanges, meta.Format)) ?? [])
                {
                    results.Add(new CheckResult(Id, Severity.Blocker, new TextRef("pipeline.compat.breaks", ("name", mod.Name), ("other", await nameOf(mods, other))),
                        await pairActions(mods, mod, other), Key: $"breaks:{key}:{other}"));
                }

                foreach (var other in meta?.Conflicts.Where(id => hits(mods, provided, id, meta.ConflictRanges, meta.Format)) ?? [])
                {
                    results.Add(new CheckResult(Id, Severity.Warning, new TextRef("pipeline.compat.conflicts", ("name", mod.Name), ("other", await nameOf(mods, other))),
                        await pairActions(mods, mod, other), Key: $"conflict:{key}:{other}"));
                }

                foreach (var dependency in meta?.Depends ?? [])
                {
                    if (_builtin.Contains(dependency) || provided.Contains(dependency) || (hasFabricApi && dependency.StartsWith("fabric-", StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    if (disabledProviders.TryGetValue(dependency, out var off))
                    {
                        results.Add(new CheckResult(Id, Severity.Blocker,
                            new TextRef("pipeline.compat.dependencyDisabled", ("name", mod.Name), ("dependency", off.Name)),
                            [
                                new CheckAction("enableDependency", new TextRef("pipeline.action.enableMod", ("name", off.Name)),
                                    (launchContext, job) => _content.SetEnabled(launchContext.Instance.Id, ContentType.Mod, off.File, true, job.Token), true),
                                await DisableAction(_content, ContentType.Mod, mod.File)
                            ], CanSilence: false));
                        continue;
                    }
                    missing.Add((mod, dependency));
                }

                if (meta == null)
                {
                    foreach (var projectId in mod.Dependencies.Where(dependency => !installedProjects.Contains(dependency)))
                    {
                        results.Add(await installDependency(mod, projectId, mod.Source == ContentSource.CurseForge ? "curseforge" : "modrinth", projectId));
                    }
                }
            }

            if (loader is LoaderType.Forge or LoaderType.NeoForge)
            {
                results.AddRange(await libraryClashes(mods));
            }

            if (missing.Count > 0)
            {
                var found = await lookupDependencies(context, missing.Select(missingDependency => missingDependency.Dependency).Distinct(StringComparer.OrdinalIgnoreCase), cancellationToken);
                foreach (var (mod, dependency) in missing)
                {
                    results.Add(found.GetValueOrDefault(dependency) is { } projectId
                        ? await installDependency(mod, dependency, "modrinth", projectId)
                        : new CheckResult(Id, Severity.Warning, new TextRef("pipeline.compat.dependencyUnavailable", ("name", mod.Name), ("dependency", dependency)),
                            [await DisableAction(_content, ContentType.Mod, mod.File)], Key: $"dependency-missing:{mod.File}:{dependency}"));
                }
            }

            if (context.Content.Shaderpacks.Any(shaderpack => shaderpack.Enabled) && !provided.Overlaps(["iris", "oculus", "optifine", "optifabric"]))
            {
                var shaderMod = loader is LoaderType.Fabric or LoaderType.Quilt or LoaderType.NeoForge ? "iris"
                    : loader == LoaderType.Forge ? "oculus" : null;
                results.Add(new CheckResult(Id, Severity.Warning, new TextRef("pipeline.compat.shaderWithoutMod"),
                    shaderMod == null
                        ? []
                        : [new CheckAction("installIris", new TextRef("pipeline.action.installShaderMod", ("name", shaderMod == "iris" ? "Iris" : "Oculus")),
                            (launchContext, job) => _content.Install(launchContext.Instance.Id, ContentType.Mod, new InstallRequest("modrinth", shaderMod), job), true)],
                    Key: "shader-without-mod"));
            }

            return results.Count == 0 ? [await Ok()] : results.DistinctBy(result => result.Message.ToString()).ToList();
        }

        private async Task<Dictionary<string, string>> lookupDependencies(LaunchContext context, IEnumerable<string> dependencyIds,
            CancellationToken cancellationToken)
        {
            var modrinth = await _providers.Get("modrinth");
            var found = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using var gate = new SemaphoreSlim(6);
            await Task.WhenAll(dependencyIds.Where(dependencyId => _textHelper.IsValidId(dependencyId.Replace('_', '-'))).Select(async dependencyId =>
            {
                await gate.WaitAsync(cancellationToken);
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(8));
                    var versions = await modrinth.GetVersions(dependencyId, context.Instance.Minecraft.Version, context.Instance.Loader.Type,
                        ProjectKind.Mod, timeout.Token);
                    if (versions.Count > 0)
                    {
                        found[dependencyId] = versions[0].ProjectId;
                    }
                }
                catch (Exception exception) when (exception is AxoException or HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
                {
                }
                finally
                {
                    gate.Release();
                }
            }));
            return new Dictionary<string, string>(found, StringComparer.OrdinalIgnoreCase);
        }

        private async Task<CheckResult> installDependency(ContentEntry mod, string label, string source, string projectId) =>
            new(Id, Severity.Warning, new TextRef("pipeline.compat.dependencyMissing", ("name", mod.Name), ("dependency", label)),
                [
                    new CheckAction("installDependency", new TextRef("pipeline.action.installNamed", ("name", label)),
                        (context, job) => _content.Install(context.Instance.Id, ContentType.Mod, new InstallRequest(source, projectId), job), true),
                    await DisableAction(_content, ContentType.Mod, mod.File)
                ], Key: $"dependency-missing:{mod.File}:{label}");

        private async Task updateLoader(LaunchContext context, JobContext job)
        {
            var loader = context.Instance.Loader.Type;
            var minecraftVersion = context.Instance.Minecraft.Version;
            if (_loaders == null || _instances == null)
            {
                context.Instance.Loader = context.Instance.Loader with { Version = null };
                context.VersionName = null;
                return;
            }
            await job.Status("pipeline.compat.loaderSearching");
            var ranges = context.Content.Mods.Where(mod => mod.Enabled && mod.Meta?.LoaderRange is { Length: > 0 }).Select(mod => mod.Meta!.LoaderRange!).ToList();
            var versions = await (await _loaders.ListVersions(loader, minecraftVersion, job.Token)).ToAsyncEnumerable()
                .OrderByDescending(async (LoaderVersionInfo loaderVersion, CancellationToken _) => await stripMinecraftPrefix(loaderVersion.Version, minecraftVersion), Comparer<string>.Create(_versionRange.Compare)).ToListAsync();
            async Task<bool> Fits(LoaderVersionInfo loaderVersion) => await ranges.ToAsyncEnumerable().AllAsync(async (string range, CancellationToken _) => _versionRange.Satisfies(await stripMinecraftPrefix(loaderVersion.Version, minecraftVersion), range));
            var pick = await versions.ToAsyncEnumerable().FirstOrDefaultAsync(async (LoaderVersionInfo version, CancellationToken _) => version.Stable && await Fits(version)) ?? await versions.ToAsyncEnumerable().FirstOrDefaultAsync(async (LoaderVersionInfo item, CancellationToken _) => await Fits(item))
                       ?? throw new AxoException("pipeline.compat.noLoaderVersion", new() { ["loader"] = await _loaderNames.Display(loader) });
            await _appLog.Info($"Loader für {context.Instance.Id}: {context.Instance.Loader.Version} → {pick.Version}");
            context.Instance = await _instances.Update(context.Instance.Id, new InstanceUpdate(Loader: loader, LoaderVersion: pick.Version),
                job.Token);
            context.VersionName = null;
        }

        private async Task useLoaderVariants(LaunchContext context, LoaderType loader, string minecraftVersion)
        {
            if (loader == LoaderType.Vanilla)
            {
                return;
            }

            foreach (var mod in context.Content.Mods)
            {
                if (mod.Meta is not { Loaders.Count: > 1 } meta || await _modCompatibility.LoaderFits([meta.Loaders[0]], loader, minecraftVersion) || !await _modCompatibility.LoaderFits(meta.Loaders, loader, minecraftVersion))
                {
                    continue;
                }

                var path = Path.Combine(context.GameDir, "mods", mod.DiskName);
                if (File.Exists(path) && (await _modMetadataReader.Read(path, await _loaderNames.ModrinthId(loader)))?.Meta is { } variant)
                {
                    mod.Meta = variant;
                }
            }
        }

        private Task<string> stripMinecraftPrefix(string loaderVersion, string minecraftVersion) =>
            Task.FromResult(loaderVersion.StartsWith(minecraftVersion + "-", StringComparison.Ordinal) ? loaderVersion[(minecraftVersion.Length + 1)..] : loaderVersion);

        private Task<string> loaderLabel(string id) => Task.FromResult(id switch
        {
            "neoforge" => "NeoForge",
            "fabric" => "Fabric",
            "forge" => "Forge",
            "quilt" => "Quilt",
            _ => id
        });

        private bool hits(List<ContentEntry> mods, HashSet<string> provided, string modId, Dictionary<string, string> ranges, int format)
        {
            if (format < ModMetadata.CurrentFormat || !provided.Contains(modId))
            {
                return false;
            }

            if (!ranges.TryGetValue(modId, out var range) || range.Trim() is "*" or "")
            {
                return true;
            }

            var versions = mods.Where(mod => string.Equals(mod.Meta?.ModId, modId, StringComparison.OrdinalIgnoreCase))
                .Select(mod => mod.Meta!.ModVersion).OfType<string>().ToList();
            return versions.Any(version => _versionRange.Satisfies(version, range, unknown: false));
        }

        private async Task<IReadOnlyList<CheckAction>> pairActions(List<ContentEntry> mods, ContentEntry mod, string otherId)
        {
            var other = mods.FirstOrDefault(candidate => candidate != mod && idsOf(candidate).Contains(otherId, StringComparer.OrdinalIgnoreCase));
            return other == null ? [await DisableAction(_content, ContentType.Mod, mod.File)] : pairActions(mods, mod, other);
        }

        private IReadOnlyList<CheckAction> pairActions(List<ContentEntry> mods, ContentEntry mod, ContentEntry other)
        {
            var otherDependents = dependentsOf(mods, other);
            var modDependents = dependentsOf(mods, mod);
            var otherFirst = otherDependents != modDependents ? otherDependents < modDependents : other.AddedAt >= mod.AddedAt;
            var disableOther = DisableNamedAction(_content, "disableOther", other, otherFirst);
            var disableThis = DisableNamedAction(_content, "disable", mod, !otherFirst);
            return otherFirst ? [disableOther, disableThis] : [disableThis, disableOther];
        }

        private async Task<IEnumerable<CheckResult>> libraryClashes(List<ContentEntry> mods)
        {
            return await iterate();
            Task<IEnumerable<CheckResult>> iterate()
            {
                return Task.FromResult(iterate1());
                IEnumerable<CheckResult> iterate1()
                {
                    var owners = new Dictionary<string, List<(ContentEntry Mod, string Library)>>(StringComparer.Ordinal);
                    foreach (var mod in mods.Where(mod => mod.Meta != null))
                    {
                        foreach (var (library, packages) in mod.Meta!.Libraries)
                        {
                            foreach (var package in packages)
                            {
                                if (!owners.TryGetValue(package, out var owner))
                                {
                                    owner = [];
                                    owners[package] = owner;
                                }

                                owner.Add((mod, library));
                            }
                        }
                    }

                    var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var owner in owners.Values.Where(owner => owner.Count > 1))
                    {
                        foreach (var first in owner)
                        {
                            foreach (var second in owner)
                            {
                                if (first.Mod == second.Mod || string.Equals(first.Library, second.Library, StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                var pairKey = string.CompareOrdinal(first.Mod.File, second.Mod.File) < 0
                                    ? $"{first.Mod.File}:{second.Mod.File}"
                                    : $"{second.Mod.File}:{first.Mod.File}";
                                if (!reported.Add(pairKey))
                                {
                                    continue;
                                }

                                yield return new CheckResult(Id, Severity.Blocker,
                                    new TextRef("pipeline.compat.libraryClash", ("name", first.Mod.Name), ("other", second.Mod.Name), ("library", first.Library)),
                                    pairActions(mods, first.Mod, second.Mod), Key: $"library-clash:{pairKey}");
                            }
                        }
                    }
                }
            }
        }

        private IEnumerable<string> idsOf(ContentEntry mod) =>
            mod.Meta is { } meta ? (meta.ModId is { } own ? meta.Provides.Prepend(own) : meta.Provides) : [];

        private int dependentsOf(List<ContentEntry> mods, ContentEntry target)
        {
            var ids = idsOf(target).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return ids.Count == 0 ? 0 : mods.Count(mod => mod != target && mod.Meta?.Depends.Any(ids.Contains) == true);
        }

        private Task<string> nameOf(List<ContentEntry> mods, string modId) =>
            Task.FromResult(mods.FirstOrDefault(mod => string.Equals(mod.Meta?.ModId, modId, StringComparison.OrdinalIgnoreCase))?.Name ?? modId);
    }
}
