using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Stats;
using AxoClient.Instances.Contract;
using AxoClient.Settings.Contract;

namespace AxoClient.Instances
{
    public sealed class PerformanceProfiles : IPerformanceProfiles
    {
        public const string Quiet = "quiet";
        public const string Balanced = "balanced";
        public const string Max = "max";

        public const string TunedJavaArgs =
            "-XX:+UseG1GC -XX:+ParallelRefProcEnabled -XX:MaxGCPauseMillis=200 -XX:+UnlockExperimentalVMOptions -XX:+DisableExplicitGC "
            + "-XX:G1NewSizePercent=30 -XX:G1MaxNewSizePercent=40 -XX:G1HeapRegionSize=8M -XX:G1ReservePercent=20";

        private readonly IInstanceManager _instances;
        private readonly ISystemInfo _systemInfo;
        private readonly ISettingsManager _settings;
        private readonly ISyncMerge _syncMerge;
        private readonly IProcessRunner _processes;

        public PerformanceProfiles(IInstanceManager instances, ISystemInfo systemInfo, ISettingsManager settings, ISyncMerge syncMerge,
            IProcessRunner processes)
        {
            _instances = instances;
            _systemInfo = systemInfo;
            _settings = settings;
            _syncMerge = syncMerge;
            _processes = processes;
        }

        public async Task<PerformanceAdvice> Advice(string instanceId, CancellationToken cancellationToken = default)
        {
            var instance = await _instances.Get(instanceId, cancellationToken);
            var modCount = await modCountOf(instanceId, cancellationToken);
            var (totalMb, _) = _systemInfo.Memory();
            var graphics = (await _systemInfo.GraphicsCards()).Select(card => card.Name).ToList();
            var dedicated = await graphics.ToAsyncEnumerable().FirstOrDefaultAsync(async (string item, CancellationToken _) => await IsDedicated(item));
            var settings = _settings.Current;
            var sharedVideo = settings.Sync.Enabled && settings.Sync.Video && instance.SyncSettings;
            return new PerformanceAdvice(await Recommend(totalMb, dedicated != null), instance.PerformanceProfile, totalMb, dedicated != null,
                dedicated ?? graphics.FirstOrDefault(), sharedVideo,
                [await Build(Quiet, modCount, totalMb, dedicated != null), await Build(Balanced, modCount, totalMb, dedicated != null), await Build(Max, modCount, totalMb, dedicated != null)]);
        }

        public async Task<PerformanceAdvice> Apply(string instanceId, string profileId, CancellationToken cancellationToken = default)
        {
            if (profileId is not (Quiet or Balanced or Max))
            {
                throw new AxoException("errors.invalidInput");
            }

            if (await _processes.Get(await _instances.ProcessKey(instanceId)) != null)
            {
                throw new AxoException("instances.running");
            }

            var advice = await Advice(instanceId, cancellationToken);
            var profile = advice.Profiles.First(candidate => candidate.Id == profileId);
            var instance = await _instances.Get(instanceId, cancellationToken);
            string? javaArgs = null;
            var ownArgs = instance.JavaArgs.Trim();
            if (ownArgs.Length == 0 || ownArgs == TunedJavaArgs)
            {
                javaArgs = profile.TunedJava ? TunedJavaArgs : "";
            }

            if (!advice.SharedVideo)
            {
                var optionsFile = Path.Combine(await _instances.GameDirectory(instanceId), "options.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(optionsFile)!);
                var current = File.Exists(optionsFile) ? await File.ReadAllTextAsync(optionsFile, cancellationToken) : null;
                await File.WriteAllTextAsync(optionsFile, await ApplyOptions(current, profile), cancellationToken);
            }

            await _instances.Update(instanceId, new InstanceUpdate(MemoryMb: profile.MemoryMb, JavaArgs: javaArgs, PerformanceProfile: profileId),
                cancellationToken);
            return advice with { Current = profileId };
        }

        internal Task<string> Recommend(long totalMb, bool dedicatedGraphics) =>
            Task.FromResult(totalMb < 6144 ? Quiet
            : !dedicatedGraphics ? totalMb < 12288 ? Quiet : Balanced
            : totalMb >= 15360 ? Max
            : Balanced);

        internal async Task<PerformanceProfile> Build(string id, int modCount, long totalMb, bool dedicatedGraphics)
        {
            var recommended = await _systemInfo.RecommendedMemoryMb(modCount, totalMb);
            var minimum = await _systemInfo.MinimumMemoryMb(modCount);
            var cap = (int)Math.Max(2048, totalMb / 2) / 512 * 512;
            return id switch
            {
                Quiet => new PerformanceProfile(Quiet, Math.Max(minimum, recommended - 1024), 8, 6, 60, 0, 1, false, false),
                Max => new PerformanceProfile(Max, Math.Min(cap, recommended + 2048), dedicatedGraphics ? 20 : 14, 10, 260, 1, 0, true, true),
                _ => new PerformanceProfile(Balanced, recommended, 12, 8, 120, 1, 0, true, false)
            };
        }

        internal async Task<string> ApplyOptions(string? text, PerformanceProfile profile)
        {
            var lines = (text ?? "").Replace("\r\n", "\n").Split('\n').ToList();
            if (lines.Count > 0 && lines[^1].Length == 0)
            {
                lines.RemoveAt(lines.Count - 1);
            }

            var existing = (await _syncMerge.ParseOptions(text ?? "")).GroupBy(option => option.Key).ToDictionary(group => group.Key, group => group.First().Value);
            var values = new List<(string Key, string Value, bool Always)>
            {
                ("renderDistance", profile.RenderDistance.ToString(), true),
                ("simulationDistance", profile.SimulationDistance.ToString(), true),
                ("maxFps", profile.MaxFps.ToString(), true),
                ("enableVsync", "false", true),
                ("graphicsMode", profile.GraphicsMode.ToString(), false),
                ("particles", profile.Particles.ToString(), false),
                ("entityShadows", profile.EntityShadows ? "true" : "false", false)
            };
            foreach (var (key, value, always) in values)
            {
                if (existing.TryGetValue(key, out var old))
                {
                    if (!await sameKind(old, value))
                    {
                        continue;
                    }

                    var index = lines.FindIndex(line => line.StartsWith(key + ":", StringComparison.Ordinal));
                    lines[index] = $"{key}:{value}";
                }
                else if (always)
                {
                    lines.Add($"{key}:{value}");
                }
            }

            return string.Join('\n', lines) + "\n";
        }

        internal Task<bool> IsDedicated(string name) =>
            Task.FromResult(name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Radeon Pro", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Intel(R) Arc", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Intel Arc", StringComparison.OrdinalIgnoreCase));

        private Task<bool> sameKind(string old, string value)
        {
            var oldIsBool = old is "true" or "false";
            var newIsBool = value is "true" or "false";
            return Task.FromResult(oldIsBool == newIsBool && (newIsBool || int.TryParse(old, out _)));
        }

        private async Task<int> modCountOf(string instanceId, CancellationToken cancellationToken)
        {
            var content = await (await _instances.ContentOf(instanceId)).Load(cancellationToken);
            return content.Mods.Count(mod => mod.Enabled && mod.Source != ContentSource.AxoClient);
        }
    }
}
