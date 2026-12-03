using System.Net;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;
using AxoClient.Instances.Contract;

namespace AxoClient.Content
{
    /// <summary>
    /// Leistungspaket für die Mods-Seite. Die Auswahl folgt den großen Leistungs-Modpacks auf Modrinth (Fabulously Optimized,
    /// Additive, Adrenaline, Sodium Plus, FPS): Basis ist, was dort fast überall drin ist und die Optik nicht verändert;
    /// „Mehr Leistung“ greift tiefer ein (Chunks, Licht, Netzwerk); Iris kommt nur auf Wunsch dazu. Für jede Instanz wird
    /// pro Mod geprüft, ob es eine Version für Minecraft-Version und Loader gibt und ob schon etwas Gleichwertiges oder
    /// Unverträgliches installiert ist (z. B. Embeddium oder OptiFine statt Sodium).
    /// </summary>
    public sealed class PerformanceMods : IPerformanceMods
    {
        public const string Core = "core";
        public const string Extra = "extra";
        public const string Shaders = "shaders";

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

        public PerformanceMods(IInstanceManager instances, IContentManager content, IContentProviders providers, IAppLog appLog)
        {
            _instances = instances;
            _content = content;
            _providers = providers;
            _appLog = appLog;
            Catalog =
            [
                // Basis: in (fast) allen Leistungs-Packs, ändert nichts am Aussehen
                new("sodium", "Sodium", Core, ["AANobbMI", "sk9rgfiA"], ["sodium", "embeddium", "rubidium"], ["optifine", "optifabric"], []),
                new("lithium", "Lithium", Core, ["gvQqBUqZ"], ["lithium", "canary", "radium"], [], []),
                new("ferritecore", "FerriteCore", Core, ["uXXizFIs"], ["ferritecore"], [], []),
                new("immediatelyfast", "ImmediatelyFast", Core, ["5ZwdcRci"], ["immediatelyfast"], [], []),
                new("entityculling", "Entity Culling", Core, ["NNAgCjsB"], ["entityculling"], [], []),
                new("modernfix", "ModernFix", Core, ["nmDcB62a", "TjSm1wrD"], ["modernfix"], [], []),
                new("dynamicfps", "Dynamic FPS", Core, ["LQ3K71Q1"], ["dynamic_fps"], [], []),
                new("moreculling", "More Culling", Core, ["51shyZVL"], ["moreculling"], [], []),
                new("badoptimizations", "BadOptimizations", Core, ["g96Z4WVZ"], ["badoptimizations"], [], []),
                new("sodiumextra", "Sodium Extra", Core, ["PtjYWJkn"], ["sodium-extra", "sodiumextra"], ["optifine", "optifabric"], ["sodium"]),
                new("sodiumoptions", "Reese's Sodium Options", Core, ["Bh37bMuy"], ["reeses-sodium-options", "reeses_sodium_options"], ["optifine", "optifabric"], ["sodium"]),
                // Mehr Leistung: Chunks, Licht, Netzwerk, Partikel; kann sich eher mit großen Inhalts-Mods beißen
                new("c2me", "C2ME", Extra, ["VSNURh3q"], ["c2me"], [], []),
                new("scalablelux", "ScalableLux", Extra, ["Ps1zyz6x"], ["scalablelux", "starlight"], [], []),
                new("krypton", "Krypton", Extra, ["fQEb0iXm"], ["krypton"], [], []),
                new("vmp", "Very Many Players", Extra, ["wnEe9KBa"], ["vmp"], [], []),
                new("particlecore", "Particle Core", Extra, ["RSeLon5O"], ["particle_core", "particlecore"], [], []),
                new("betterblockentities", "Better Block Entities", Extra, ["ONZm0H7Y"], ["betterblockentities"], [], []),
                new("clumps", "Clumps", Extra, ["Wnxd13zP"], ["clumps"], [], []),
                // Shader nur auf Wunsch
                new("iris", "Iris Shaders", Shaders, ["YL57xq9U", "GchcoXML"], ["iris", "oculus"], ["optifine", "optifabric"], ["sodium"])
            ];
        }

        public IReadOnlyList<PerformanceModDefinition> Catalog { get; }

        public async Task<PerformanceModsPreview> Preview(string instanceId, CancellationToken cancellationToken = default)
        {
            var instance = await _instances.Get(instanceId, cancellationToken);
            var loader = instance.Loader.Type.ToString().ToLowerInvariant();
            if (!_content.SupportsMods(instance))
            {
                return new PerformanceModsPreview(false, false, instance.Minecraft.Version, loader, []);
            }

            var document = await _content.Sync(instanceId, cancellationToken);
            var provider = _providers.Get(Source);
            var lookups = Catalog.Select(async definition => (definition.Key, Version: await bestVersion(definition, instance, cancellationToken)));
            var versions = (await Task.WhenAll(lookups)).ToDictionary(lookup => lookup.Key, lookup => lookup.Version);

            IReadOnlyDictionary<string, ContentProject> projects;
            try
            {
                projects = await provider.GetProjects(Catalog.Select(definition => versions[definition.Key]?.ProjectId ?? definition.ProjectIds[0]), cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                // Nur Namen und Icons: ohne geht es auch
                _appLog.Warn("Leistungspaket: Projektdaten nicht geladen", exception);
                projects = new Dictionary<string, ContentProject>();
            }

            return new PerformanceModsPreview(true, !instance.ModLock.CanAdd(), instance.Minecraft.Version, loader, Evaluate(document.Mods, versions, projects));
        }

        public async Task<PerformanceModsResult> Install(string instanceId, IReadOnlyCollection<string> keys, JobContext job)
        {
            var preview = await Preview(instanceId, job.Token);
            if (!preview.Supported)
            {
                throw new AxoException("performanceMods.unsupported");
            }

            if (preview.Locked)
            {
                throw new AxoException("content.modLock.full");
            }

            var chosen = preview.Mods.Where(option => keys.Contains(option.Key) && option.State is Available or Disabled).ToList();
            var installed = new List<string>();
            var failed = new List<string>();
            for (var index = 0; index < chosen.Count; index++)
            {
                var option = chosen[index];
                job.Status("performanceMods.installing", ("name", option.Name));
                try
                {
                    if (option.State == Disabled)
                    {
                        await _content.SetEnabled(instanceId, ContentType.Mod, option.File!, true, job.Token);
                    }
                    else if (!(await _content.Sync(instanceId, job.Token)).Mods.Any(mod => mod.ProjectId == option.ProjectId))
                    {
                        // Nur, wenn sie nicht schon als Abhängigkeit einer vorigen Paket-Mod gekommen ist
                        await _content.Install(instanceId, ContentType.Mod, new InstallRequest(Source, option.ProjectId!, option.VersionId),
                            job.Sub((double)index / chosen.Count, (double)(index + 1) / chosen.Count));
                    }

                    installed.Add(option.Name);
                }
                catch (Exception exception) when (exception is AxoException or HttpRequestException)
                {
                    _appLog.Warn($"Leistungspaket: {option.Name} nicht installiert", exception);
                    failed.Add(option.Name);
                }
            }

            job.Report(1);
            return new PerformanceModsResult(installed, failed);
        }

        /// <summary>Zustand jeder Paket-Mod aus den installierten Mods und den gefundenen Versionen (ohne Netzwerk).</summary>
        internal IReadOnlyList<PerformanceModOption> Evaluate(IReadOnlyList<ContentEntry> mods, IReadOnlyDictionary<string, ContentVersion?> versions,
            IReadOnlyDictionary<string, ContentProject> projects)
        {
            var options = new Dictionary<string, PerformanceModOption>();
            foreach (var definition in Catalog)
            {
                var version = versions.GetValueOrDefault(definition.Key);
                var project = projects.GetValueOrDefault(version?.ProjectId ?? definition.ProjectIds[0]);
                var name = project?.Title ?? definition.Name;
                var existing = mods.FirstOrDefault(mod => provides(definition, mod));
                var blocker = mods.FirstOrDefault(mod => mod.Enabled && conflicts(definition, mod));
                var option = new PerformanceModOption(definition.Key, name, definition.Group, Available, version?.ProjectId, version?.Id, project?.IconUrl, null, null);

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
                    // Ohne die vorausgesetzte Paket-Mod geht es auch mit dieser nicht
                    foreach (var required in definition.Requires.Select(key => options.GetValueOrDefault(key)).OfType<PerformanceModOption>())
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

            return Catalog.Select(definition => options[definition.Key]).ToList();
        }

        private async Task<ContentVersion?> bestVersion(PerformanceModDefinition definition, Instance instance, CancellationToken cancellationToken)
        {
            var provider = _providers.Get(Source);
            foreach (var projectId in definition.ProjectIds)
            {
                IReadOnlyList<ContentVersion> versions;
                try
                {
                    versions = await provider.GetVersions(projectId, instance.Minecraft.Version, instance.Loader.Type, ProjectKind.Mod, cancellationToken);
                }
                catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
                {
                    // Projekt bei Modrinth entfernt: wie „keine passende Version“
                    continue;
                }

                var best = versions.FirstOrDefault(version => version.Channel == "release") ?? versions.FirstOrDefault();
                if (best != null)
                {
                    return best;
                }
            }

            return null;
        }

        private bool provides(PerformanceModDefinition definition, ContentEntry mod) =>
            (mod.ProjectId != null && definition.ProjectIds.Contains(mod.ProjectId)) || modIds(mod).Overlaps(definition.ModIds);

        /// <summary>Über Mod-Ids, und bei Jars ohne Metadaten (OptiFine) über den Dateinamen.</summary>
        private bool conflicts(PerformanceModDefinition definition, ContentEntry mod) =>
            modIds(mod).Overlaps(definition.Conflicts)
            || definition.Conflicts.Any(conflict => mod.File.Contains(conflict, StringComparison.OrdinalIgnoreCase));

        private HashSet<string> modIds(ContentEntry mod)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (mod.Meta?.ModId is { Length: > 0 } modId)
            {
                ids.Add(modId);
            }

            ids.UnionWith(mod.Meta?.Provides ?? []);
            return ids;
        }
    }
}
