using AxoClient.Common;
using AxoClient.Content;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Stats;
using AxoClient.Instances;
using AxoClient.Integrations;

namespace AxoClient.Tests
{
    public class PlaytimeStatsTests
    {
        private readonly TestServices _services = new();

        private Task<(Instance, ActivityLog)> instance(string id, params (string Day, long Seconds)[] days)
        {
            var log = new ActivityLog { TotalSeconds = days.Sum(day => day.Seconds), FirstPlayed = days.Select(day => day.Day).Order().FirstOrDefault() };
            foreach (var (day, seconds) in days)
            {
                log.Days[day] = seconds;
            }

            return Task.FromResult<(Instance, ActivityLog)>((new Instance { Id = id, Name = id.ToUpperInvariant() }, log));
        }

        [Fact]
        public async Task SummarizeAddsDaysAcrossInstancesAndCountsStreaks()
        {
            var stats = await _services.Create<PlaytimeStats>();
            var logs = new[]
            {
                await instance("a", ("2026-12-01", 3600), ("2026-12-02", 600), ("2026-11-20", 7200)),
                await instance("b", ("2026-12-02", 1200), ("2026-12-03", 30), ("2025-06-01", 999))
            };

            var overview = await stats.Summarize(logs, [], new DateTime(2026, 12, 3));

            Assert.Equal(3600 + 600 + 7200 + 1200 + 30 + 999, overview.TotalSeconds);
            Assert.Equal(1800, overview.Days["2026-12-02"]);
            Assert.Equal(2, overview.CurrentStreak);
            Assert.Equal(2, overview.LongestStreak);
            Assert.Equal(4, overview.ActiveDays);
            Assert.Equal(3600 + 600 + 1200 + 30, overview.Last7DaysSeconds);
            Assert.Equal("2025-06-01", overview.FirstPlayed);
            Assert.Equal("a", overview.Instances[0].Id);
            Assert.Equal(2026, overview.Year.Year);
            Assert.Equal(11, overview.Year.TopMonth);
            Assert.Equal("2026-11-20", overview.Year.BestDay);
            Assert.Equal("a", overview.Year.TopInstanceId);
            Assert.Equal(3600, overview.Weekdays[1]);
        }
    }

    public class PerformanceTrackerTests : IAsyncLifetime
    {
        private PerformanceTracker _tracker = null!;

        public async Task InitializeAsync()
        {
            _tracker = await new TestServices().Create<PerformanceTracker>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        private Task<PerformanceSession> session(string modSet, int fps, int minutes = 10, string? profile = null) =>
            Task.FromResult<PerformanceSession>(new() { ModSet = modSet, AverageFps = fps, Minutes = minutes, Profile = profile });

        [Fact]
        public async Task FirstSessionAfterModChangeThatIsMuchSlowerIsReported()
        {
            var log = new PerformanceLog();
            await _tracker.Add(log, await session("old", 120), ["Sodium"]);
            await _tracker.Add(log, await session("old", 110), ["Sodium"]);
            var latest = await session("new", 60);
            await _tracker.Add(log, latest, ["Sodium", "Heavy Shaders"]);

            var drop = await _tracker.FindDrop(log, latest);

            Assert.NotNull(drop);
            Assert.Equal(120, drop.BeforeFps);
            Assert.Equal(60, drop.AfterFps);
            Assert.Equal(50, drop.Percent);
            Assert.Equal(["Heavy Shaders"], drop.Added);
        }

        [Fact]
        public async Task NoReportForSmallDropsSameModsOrOtherProfile()
        {
            var log = new PerformanceLog();
            await _tracker.Add(log, await session("old", 100), []);
            var small = await session("new", 90);
            await _tracker.Add(log, small, []);
            Assert.Null(await _tracker.FindDrop(log, small));

            var again = await session("new", 40);
            await _tracker.Add(log, again, []);
            Assert.Null(await _tracker.FindDrop(log, again));

            var other = new PerformanceLog();
            await _tracker.Add(other, await session("old", 100, profile: "balanced"), []);
            var maxProfile = await session("new", 40, profile: "max");
            await _tracker.Add(other, maxProfile, []);
            Assert.Null(await _tracker.FindDrop(other, maxProfile));
        }

        [Fact]
        public async Task OldSessionsAndUnusedModSetsAreDropped()
        {
            var log = new PerformanceLog();
            for (var index = 0; index < 35; index++)
            {
                await _tracker.Add(log, await session("set" + index, 100), ["mod" + index]);
            }

            Assert.Equal(30, log.Sessions.Count);
            Assert.Equal(30, log.ModSets.Count);
            Assert.False(log.ModSets.ContainsKey("set0"));
        }

        [Fact]
        public async Task PercentileAndFingerprint()
        {
            Assert.Equal(10, await _tracker.Percentile([50, 10, 40, 30, 20], 5));
            Assert.Equal(30, await _tracker.Percentile([50, 10, 40, 30, 20], 50));

            var content = new ContentDocument();
            content.Mods.Add(new ContentEntry { File = "a.jar", Hashes = new ContentHashes("aaa", null) });
            content.Mods.Add(new ContentEntry { File = "axo.jar", Source = ContentSource.AxoClient, Hashes = new ContentHashes("zzz", null) });
            var first = await _tracker.Fingerprint(content);
            content.Mods.Add(new ContentEntry { File = "b.jar", Enabled = false, Hashes = new ContentHashes("bbb", null) });
            Assert.Equal(first, await _tracker.Fingerprint(content));
            content.Mods[2].Enabled = true;
            Assert.NotEqual(first, await _tracker.Fingerprint(content));
        }
    }

    public class PerformanceProfilesTests : IAsyncLifetime
    {
        private PerformanceProfiles _profiles = null!;

        public async Task InitializeAsync()
        {
            _profiles = await new TestServices().Create<PerformanceProfiles>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Fact]
        public async Task ApplyOptionsKeepsOtherLinesAndOnlyTouchesKnownFormats()
        {
            var text = "version:3955\nrenderDistance:32\ngraphicsMode:2\nparticles:\"all\"\nkey_key.jump:key.keyboard.space\n";
            var profile = await _profiles.Build(PerformanceProfiles.Quiet, 10, 16384, true);

            var result = await _profiles.ApplyOptions(text, profile);

            Assert.Contains("version:3955\n", result);
            Assert.Contains("renderDistance:8\n", result);
            Assert.Contains("graphicsMode:0\n", result);
            Assert.Contains("particles:\"all\"\n", result);
            Assert.Contains("key_key.jump:key.keyboard.space\n", result);
            Assert.Contains("simulationDistance:6\n", result);
            Assert.Contains("maxFps:60\n", result);
            Assert.DoesNotContain("entityShadows", result);
        }

        [Fact]
        public async Task RecommendationFollowsHardware()
        {
            Assert.Equal(PerformanceProfiles.Quiet, await _profiles.Recommend(4096, true));
            Assert.Equal(PerformanceProfiles.Quiet, await _profiles.Recommend(8192, false));
            Assert.Equal(PerformanceProfiles.Balanced, await _profiles.Recommend(16384, false));
            Assert.Equal(PerformanceProfiles.Balanced, await _profiles.Recommend(8192, true));
            Assert.Equal(PerformanceProfiles.Max, await _profiles.Recommend(32768, true));
            Assert.True(await _profiles.IsDedicated("NVIDIA GeForce RTX 4070"));
            Assert.True(await _profiles.IsDedicated("AMD Radeon RX 7800 XT"));
            Assert.False(await _profiles.IsDedicated("AMD Radeon(TM) Graphics"));
            Assert.False(await _profiles.IsDedicated("Intel(R) UHD Graphics 620"));
        }

        [Fact]
        public async Task MaxProfileNeverTakesMoreThanHalfTheRam()
        {
            var profile = await _profiles.Build(PerformanceProfiles.Max, 250, 8192, true);
            Assert.True(profile.MemoryMb <= 4096);
            Assert.True(profile.TunedJava);
        }
    }

    public class WorkingStatesTests : TempInstanceTest
    {
        [Fact]
        public async Task RestoreBringsBackModsAndConfigAndUndoReverts()
        {
            var states = await Services.Get<IWorkingStates>();
            var instance = await Instances.Create(new CreateInstanceRequest("Test", "1.21.1", LoaderType.Fabric, "0.16.0"));
            var mods = await Content.Folder(instance.Id, ContentType.Mod);
            var config = Path.Combine(await Instances.GameDirectory(instance.Id), "config");
            await WriteZip(Path.Combine(mods, "sodium.jar"), "sodium");
            await WriteZip(Path.Combine(mods, "lithium.jar"), "lithium");
            Directory.CreateDirectory(config);
            await File.WriteAllTextAsync(Path.Combine(config, "sodium.json"), "good");

            await states.Save(instance.Id);
            Assert.False((await states.Info(instance.Id))!.Differs);

            await WriteZip(Path.Combine(mods, "broken.jar"), "broken");
            File.Delete(Path.Combine(mods, "lithium.jar"));
            await Content.Sync(instance.Id);
            await Content.SetEnabled(instance.Id, ContentType.Mod, "sodium.jar", false);
            await File.WriteAllTextAsync(Path.Combine(config, "sodium.json"), "bad");

            var info = await states.Info(instance.Id);
            Assert.True(info!.Differs);
            Assert.Equal(["broken"], info.Added);
            Assert.Equal(["lithium"], info.Removed);
            Assert.Equal(["sodium"], info.Changed);

            await states.Restore(instance.Id, new JobContext(CancellationToken.None));

            Assert.True(File.Exists(Path.Combine(mods, "sodium.jar")));
            Assert.True(File.Exists(Path.Combine(mods, "lithium.jar")));
            Assert.False(File.Exists(Path.Combine(mods, "broken.jar")));
            Assert.Equal("good", await File.ReadAllTextAsync(Path.Combine(config, "sodium.json")));
            var restored = await states.Info(instance.Id);
            Assert.False(restored!.Differs);
            Assert.NotNull(restored.UndoSavedAt);
            var document = await Content.Sync(instance.Id);
            Assert.Null(document.CheckedAt);

            await states.Undo(instance.Id, new JobContext(CancellationToken.None));

            Assert.True(File.Exists(Path.Combine(mods, "broken.jar")));
            Assert.True(File.Exists(Path.Combine(mods, "sodium.jar.disabled")));
            Assert.False(File.Exists(Path.Combine(mods, "lithium.jar")));
            Assert.Equal("bad", await File.ReadAllTextAsync(Path.Combine(config, "sodium.json")));
            Assert.Null((await states.Info(instance.Id))!.UndoSavedAt);
            Assert.Equal(2, Directory.GetFiles(Path.Combine(Paths.Instance(instance.Id), "working", "files")).Length);
        }

        [Fact]
        public async Task UpdatedModCountsAsChangedNotAddedAndRemoved()
        {
            var states = await Services.Create<WorkingStates>();
            var (added, removed, changed) = await states.Compare(
                [new ContentEntry { File = "sodium-2.jar", Name = "Sodium", ProjectId = "AANobbMI" }],
                [new ContentEntry { File = "sodium-1.jar", Name = "Sodium", ProjectId = "AANobbMI" }]);

            Assert.Empty(added);
            Assert.Empty(removed);
            Assert.Equal(["Sodium"], changed);
        }
    }
}
