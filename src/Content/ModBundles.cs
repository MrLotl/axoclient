using System.Net;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;
using AxoClient.Instances.Contract;

namespace AxoClient.Content
{
    public sealed class ModBundles : IModBundles
    {
        public const string Performance = "performance";
        public const string Recommended = "recommended";

        private const string ConnectorProjectId = "u58R1TMW";

        public const string Available = "available";
        public const string Installed = "installed";
        public const string Disabled = "disabled";
        public const string Unavailable = "unavailable";
        public const string Conflicting = "conflict";

        private const string Source = "modrinth";

        private readonly IInstanceManager _instances;
        private readonly IContentManager _content;
        private readonly IContentProviders _providers;
        private readonly IAppLog _appLog;
        private readonly Dictionary<string, IReadOnlyList<BundleModDefinition>> _catalogs;

        public ModBundles(IInstanceManager instances, IContentManager content, IContentProviders providers, IAppLog appLog)
        {
            _instances = instances;
            _content = content;
            _providers = providers;
            _appLog = appLog;
            _catalogs = new Dictionary<string, IReadOnlyList<BundleModDefinition>>
            {
                [Performance] =
                [
                    new("sodium", "Sodium", "core", true, ["AANobbMI", "sk9rgfiA"], ["sodium", "embeddium", "rubidium"], ["optifine", "optifabric"], []),
                    new("lithium", "Lithium", "core", true, ["gvQqBUqZ"], ["lithium", "canary", "radium"], [], []),
                    new("ferritecore", "FerriteCore", "core", true, ["uXXizFIs"], ["ferritecore"], [], []),
                    new("immediatelyfast", "ImmediatelyFast", "core", true, ["5ZwdcRci"], ["immediatelyfast"], [], []),
                    new("entityculling", "Entity Culling", "core", true, ["NNAgCjsB"], ["entityculling"], [], []),
                    new("modernfix", "ModernFix", "core", true, ["nmDcB62a", "TjSm1wrD"], ["modernfix"], [], []),
                    new("dynamicfps", "Dynamic FPS", "core", true, ["LQ3K71Q1"], ["dynamic_fps"], [], []),
                    new("moreculling", "More Culling", "core", true, ["51shyZVL"], ["moreculling"], [], []),
                    new("badoptimizations", "BadOptimizations", "core", true, ["g96Z4WVZ"], ["badoptimizations"], [], []),
                    new("sodiumextra", "Sodium Extra", "core", true, ["PtjYWJkn"], ["sodium-extra", "sodiumextra"], ["optifine", "optifabric"], ["sodium"]),
                    new("sodiumoptions", "Reese's Sodium Options", "core", true, ["Bh37bMuy"], ["reeses-sodium-options", "reeses_sodium_options"], ["optifine", "optifabric"], ["sodium"]),
                    new("scalablelux", "ScalableLux", "extra", false, ["Ps1zyz6x"], ["scalablelux", "starlight"], [], []),
                    new("krypton", "Krypton", "extra", false, ["fQEb0iXm"], ["krypton"], [], []),
                    new("particlecore", "Particle Core", "extra", false, ["RSeLon5O"], ["particle_core", "particlecore"], [], []),
                    new("betterblockentities", "Better Block Entities", "extra", false, ["ONZm0H7Y"], ["betterblockentities"], [], []),
                    new("clumps", "Clumps", "extra", false, ["Wnxd13zP"], ["clumps"], [], [])
                ],
                [Recommended] =
                [
                    new("modmenu", "Mod Menu", "comfort", true, ["mOgUt4GM"], ["modmenu"], [], []),
                    new("controlling", "Controlling", "comfort", true, ["xv94TkTM"], ["controlling"], [], []),
                    new("searchables", "Searchables", "comfort", true, ["fuuu3xnx"], ["searchables"], [], []),
                    new("jei", "Just Enough Items", "comfort", true, ["u6dRKJwZ"], ["jei"], [], []),
                    new("jade", "Jade", "comfort", true, ["nvQzSEkH"], ["jade", "wthit"], [], []),
                    new("appleskin", "AppleSkin", "comfort", true, ["EsAfCjCV"], ["appleskin"], [], []),
                    new("mousetweaks", "Mouse Tweaks", "comfort", true, ["aC3cM3Vq"], ["mousetweaks"], [], []),
                    new("inventoryprofiles", "Inventory Profiles Next", "comfort", true, ["O7RBXm3n"], ["inventoryprofilesnext"], [], []),
                    new("zoomify", "Zoomify", "comfort", true, ["w7ThoJFB"], ["zoomify"], [], []),
                    new("fullbright", "Full Brightness Toggle", "comfort", true, ["aEK1KhsC"], ["fullbrightnesstoggle"], [], []),
                    new("shulkertooltip", "Shulker Box Tooltip", "comfort", true, ["2M01OLQq"], ["shulkerboxtooltip"], [], []),
                    new("chatheads", "Chat Heads", "comfort", true, ["Wb5oqrBJ"], ["chat_heads"], [], []),
                    new("betterf3", "BetterF3", "comfort", false, ["8shC1gFX"], ["betterf3"], [], []),
                    new("skinlayers", "3D Skin Layers", "looks", true, ["zV5r3pPn"], ["skinlayers3d"], [], []),
                    new("emf", "Entity Model Features", "looks", true, ["4I1XuqiY"], ["entity_model_features"], [], []),
                    new("etf", "Entity Texture Features", "looks", true, ["BVzZfTc1"], ["entity_texture_features"], [], []),
                    new("waveycapes", "Wavey Capes", "looks", true, ["kYuIpRLv"], ["waveycapes"], [], []),
                    new("continuity", "Continuity", "looks", false, ["1IjD5062"], ["continuity"], [], []),
                    new("animations", "Not Enough Animations", "looks", false, ["MPCX6s5C"], ["notenoughanimations"], [], []),
                    new("dynamiclights", "LambDynamicLights", "looks", false, ["yBW8D80W"], ["lambdynlights"], [], []),
                    new("iris", "Iris Shaders", "looks", false, ["YL57xq9U", "GchcoXML"], ["iris", "oculus"], ["optifine", "optifabric"], []),
                    new("distanthorizons", "Distant Horizons", "distance", false, ["uCdwusMi"], ["distanthorizons"], ["voxy"], []),
                    new("voxy", "Voxy", "distance", false, ["fxxUqruK"], ["voxy"], ["distanthorizons"], []),
                    new("freecam", "Freecam", "tools", false, ["XeEZ3fK2"], ["freecam"], [], []),
                    new("minimap", "Xaero's Minimap", "tools", false, ["1bokaNcj"], ["xaerominimap", "xaerominimapfair"], [], []),
                    new("worldmap", "Xaero's World Map", "tools", false, ["NcUtCpym"], ["xaeroworldmap"], [], [])
                ]
            };
        }

        public Task<IReadOnlyList<BundleModDefinition>> Catalog(string bundle) =>
            Task.FromResult(_catalogs.GetValueOrDefault(bundle) ?? throw new AxoException("errors.invalidInput"));

        public async Task<ModBundlePreview> Preview(string instanceId, string bundle, CancellationToken cancellationToken = default)
        {
            var catalog = await Catalog(bundle);
            var instance = await _instances.Get(instanceId, cancellationToken);
            var loader = instance.Loader.Type.ToString().ToLowerInvariant();
            if (!await _content.SupportsMods(instance))
            {
                return new ModBundlePreview(bundle, false, false, instance.Minecraft.Version, loader, []);
            }

            var document = await _content.Sync(instanceId, cancellationToken);
            var provider = await _providers.Get(Source);
            var lookups = catalog.Select(async definition => (definition.Key, Version: await bestVersion(definition, instance, cancellationToken)));
            var versions = (await Task.WhenAll(lookups)).ToDictionary(lookup => lookup.Key, lookup => lookup.Version);

            IReadOnlyDictionary<string, ContentProject> projects;
            try
            {
                projects = await provider.GetProjects(catalog.Select(definition => versions[definition.Key]?.ProjectId ?? definition.ProjectIds[0]), cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                _appLog.Warn("Mod-Bündel: Projektdaten nicht geladen", exception);
                projects = new Dictionary<string, ContentProject>();
            }

            return new ModBundlePreview(bundle, true, !await instance.ModLock.CanAdd(), instance.Minecraft.Version, loader,
                await Evaluate(catalog, document.Mods, versions, projects));
        }

        public async Task<ModBundleResult> Install(string instanceId, string bundle, IReadOnlyCollection<string> keys, JobContext job)
        {
            var preview = await Preview(instanceId, bundle, job.Token);
            if (!preview.Supported)
            {
                throw new AxoException("modBundles.unsupported");
            }

            if (preview.Locked)
            {
                throw new AxoException("content.modLock.full");
            }

            var chosen = preview.Mods.Where(option => keys.Contains(option.Key) && option.State is Available or Disabled).ToList();
            chosen = chosen.Where((option, index) => !chosen.Take(index).Any(earlier => earlier.Excludes.Contains(option.Key))).ToList();
            var installed = new List<string>();
            var failed = new List<string>();
            for (var index = 0; index < chosen.Count; index++)
            {
                var option = chosen[index];
                await job.Status("modBundles.installing", ("name", option.Name));
                try
                {
                    if (option.State == Disabled)
                    {
                        await _content.SetEnabled(instanceId, ContentType.Mod, option.File!, true, job.Token);
                    }
                    else if (!(await _content.Sync(instanceId, job.Token)).Mods.Any(mod => mod.ProjectId == option.ProjectId))
                    {
                        await _content.Install(instanceId, ContentType.Mod, new InstallRequest(Source, option.ProjectId!, option.VersionId),
                            job.Sub((double)index / chosen.Count, (double)(index + 1) / chosen.Count));
                    }

                    installed.Add(option.Name);
                }
                catch (Exception exception) when (exception is AxoException or HttpRequestException)
                {
                    _appLog.Warn($"Mod-Bündel {bundle}: {option.Name} nicht installiert", exception);
                    failed.Add(option.Name);
                }
            }

            await job.Report(1);
            return new ModBundleResult(installed, failed);
        }

        internal async Task<IReadOnlyList<BundleModOption>> Evaluate(IReadOnlyList<BundleModDefinition> catalog, IReadOnlyList<ContentEntry> mods,
            IReadOnlyDictionary<string, ContentVersion?> versions, IReadOnlyDictionary<string, ContentProject> projects)
        {
            var options = new Dictionary<string, BundleModOption>();
            foreach (var definition in catalog)
            {
                var version = versions.GetValueOrDefault(definition.Key);
                var project = projects.GetValueOrDefault(version?.ProjectId ?? definition.ProjectIds[0]);
                var name = project?.Title ?? definition.Name;
                var existing = await mods.ToAsyncEnumerable().FirstOrDefaultAsync(async (ContentEntry mod, CancellationToken _) => await provides(definition, mod));
                var excludes = catalog.Where(other => other.Key != definition.Key && other.ModIds.Intersect(definition.Conflicts, StringComparer.OrdinalIgnoreCase).Any())
                    .Select(other => other.Key).ToList();
                var blocker = await mods.ToAsyncEnumerable().FirstOrDefaultAsync(async (ContentEntry mod, CancellationToken _) => mod.Enabled && (await conflicts(definition, mod)
                    || await catalog.ToAsyncEnumerable().AnyAsync(async (BundleModDefinition other, CancellationToken _) => excludes.Contains(other.Key) && await provides(other, mod))
                    || await rejects(mod, definition)
                    || version?.Dependencies.Any(dependency => dependency.Kind == DependencyKind.Incompatible
                                                               && dependency.ProjectId != null && dependency.ProjectId == mod.ProjectId) == true));
                var option = new BundleModOption(definition.Key, name, definition.Group, definition.Preselected, Available, version?.ProjectId, version?.Id,
                    project?.IconUrl, null, null, excludes);

                if (existing != null)
                {
                    option = option with { State = existing.Enabled ? Installed : Disabled, File = existing.File };
                }
                else if (blocker != null)
                {
                    option = option with { State = Conflicting, Conflict = blocker.Name };
                }
                else if (version == null)
                {
                    option = option with { State = Unavailable };
                }
                else
                {
                    foreach (var required in definition.Requires.Select(key => options.GetValueOrDefault(key)).OfType<BundleModOption>())
                    {
                        if (required.State is Conflicting or Unavailable)
                        {
                            option = option with { State = required.State, Conflict = required.Conflict };
                            break;
                        }
                    }
                }

                options[definition.Key] = option;
            }

            return catalog.Select(definition => options[definition.Key]).ToList();
        }

        private async Task<ContentVersion?> bestVersion(BundleModDefinition definition, Instance instance, CancellationToken cancellationToken)
        {
            var provider = await _providers.Get(Source);
            foreach (var projectId in definition.ProjectIds)
            {
                IReadOnlyList<ContentVersion> versions;
                try
                {
                    versions = await provider.GetVersions(projectId, instance.Minecraft.Version, instance.Loader.Type, ProjectKind.Mod, cancellationToken);
                }
                catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
                {
                    continue;
                }

                var usable = versions.Where(version => !version.Dependencies.Any(dependency =>
                    dependency.Kind == DependencyKind.Required && dependency.ProjectId == ConnectorProjectId)).ToList();
                var best = usable.FirstOrDefault(version => version.Channel == "release") ?? usable.FirstOrDefault();
                if (best != null)
                {
                    return best;
                }
            }

            return null;
        }

        private Task<bool> rejects(ContentEntry mod, BundleModDefinition definition) =>
            Task.FromResult(mod.Meta is { } meta && meta.Breaks.Concat(meta.Conflicts).Any(id => definition.ModIds.Contains(id, StringComparer.OrdinalIgnoreCase)));

        private async Task<bool> provides(BundleModDefinition definition, ContentEntry mod) =>
            (mod.ProjectId != null && definition.ProjectIds.Contains(mod.ProjectId)) || (await modIds(mod)).Overlaps(definition.ModIds);

        private async Task<bool> conflicts(BundleModDefinition definition, ContentEntry mod) =>
            (await modIds(mod)).Overlaps(definition.Conflicts)
            || definition.Conflicts.Any(conflict => mod.File.Contains(conflict, StringComparison.OrdinalIgnoreCase));

        private Task<HashSet<string>> modIds(ContentEntry mod)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (mod.Meta?.ModId is { Length: > 0 } modId)
            {
                ids.Add(modId);
            }

            ids.UnionWith(mod.Meta?.Provides ?? []);
            return Task.FromResult(ids);
        }
    }
}
