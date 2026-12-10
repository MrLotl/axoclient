using AxoClient.Common;
using AxoClient.Content;
using AxoClient.DataModel.Content;

namespace AxoClient.Tests
{
    public class ModBundlesTests : IAsyncLifetime
    {
        private ModBundles _bundles = null!;

        public async Task InitializeAsync()
        {
            _bundles = await new TestServices().Create<ModBundles>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        private Task<ContentVersion> version(string projectId) =>
            Task.FromResult<ContentVersion>(new("modrinth", projectId + "-v", projectId, "1.0", "1.0", "release", DateTimeOffset.UtcNow, ["1.21.4"], ["fabric"], [], []));

        private async Task<Dictionary<string, ContentVersion?>> versionsExcept(string bundle, params string[] missing)
        {
            var result = new Dictionary<string, ContentVersion?>();
            foreach (var definition in await _bundles.Catalog(bundle))
            {
                result.Add(definition.Key, missing.Contains(definition.Key) ? null : await version(definition.ProjectIds[0]));
            }
            return result;
        }

        private async Task<IReadOnlyList<BundleModOption>> evaluate(string bundle, List<ContentEntry> mods, params string[] missing) =>
            await _bundles.Evaluate(await _bundles.Catalog(bundle), mods, await versionsExcept(bundle, missing), new Dictionary<string, ContentProject>());

        private Task<BundleModOption> find(IReadOnlyList<BundleModOption> options, string key) =>
            Task.FromResult(options.Single(option => option.Key == key));

        [Fact]
        public async Task EmptyInstanceGetsEverythingThatHasAVersion()
        {
            var options = await evaluate(ModBundles.Performance, [], "krypton");

            Assert.Equal((await _bundles.Catalog(ModBundles.Performance)).Count, options.Count);
            Assert.Equal(ModBundles.Available, (await find(options, "sodium")).State);
            Assert.Equal("AANobbMI-v", (await find(options, "sodium")).VersionId);
            Assert.True((await find(options, "sodium")).Preselected);
            Assert.Equal(ModBundles.Unavailable, (await find(options, "krypton")).State);
            Assert.False((await find(options, "krypton")).Preselected);
        }

        [Fact]
        public async Task EquivalentModsCountAsInstalledAndDisabledOnesAreFound()
        {
            var mods = new List<ContentEntry>
            {
                new() { File = "embeddium.jar", Name = "Embeddium", Meta = new ModMetadata { ModId = "embeddium" } },
                new() { File = "lithium.jar", Name = "Lithium", ProjectId = "gvQqBUqZ", Enabled = false }
            };

            var options = await evaluate(ModBundles.Performance, mods);

            Assert.Equal(ModBundles.Installed, (await find(options, "sodium")).State);
            Assert.Equal(ModBundles.Disabled, (await find(options, "lithium")).State);
            Assert.Equal("lithium.jar", (await find(options, "lithium")).File);
        }

        [Fact]
        public async Task OptiFineBlocksSodiumAndEverythingThatNeedsIt()
        {
            var mods = new List<ContentEntry> { new() { File = "OptiFine_1.21.4_HD_U_J3.jar", Name = "OptiFine" } };

            var performance = await evaluate(ModBundles.Performance, mods);
            var recommended = await evaluate(ModBundles.Recommended, mods);

            Assert.Equal(ModBundles.Conflicting, (await find(performance, "sodium")).State);
            Assert.Equal("OptiFine", (await find(performance, "sodium")).Conflict);
            Assert.Equal(ModBundles.Conflicting, (await find(performance, "sodiumextra")).State);
            Assert.Equal(ModBundles.Available, (await find(performance, "lithium")).State);
            Assert.Equal(ModBundles.Conflicting, (await find(recommended, "iris")).State);
        }

        [Fact]
        public async Task ModsThatNeedAnUnavailableModAreUnavailableToo()
        {
            var options = await evaluate(ModBundles.Performance, [], "sodium");

            Assert.Equal(ModBundles.Unavailable, (await find(options, "sodiumoptions")).State);
            Assert.Equal(ModBundles.Available, (await find(options, "entityculling")).State);
        }

        [Fact]
        public async Task DistantHorizonsAndVoxyExcludeEachOther()
        {
            var options = await evaluate(ModBundles.Recommended, []);

            Assert.Equal(["voxy"], (await find(options, "distanthorizons")).Excludes);
            Assert.Equal(["distanthorizons"], (await find(options, "voxy")).Excludes);
            Assert.Empty((await find(options, "jei")).Excludes);

            var withDistantHorizons = await evaluate(ModBundles.Recommended,
                [new ContentEntry { File = "dh.jar", Name = "Distant Horizons", ProjectId = "uCdwusMi" }]);
            Assert.Equal(ModBundles.Installed, (await find(withDistantHorizons, "distanthorizons")).State);
            Assert.Equal(ModBundles.Conflicting, (await find(withDistantHorizons, "voxy")).State);
        }

        [Fact]
        public async Task ModsThatAnInstalledModRejectsAreNotOffered()
        {
            var sable = new ContentEntry { File = "sable.jar", Name = "Sable", Meta = new ModMetadata { ModId = "sable", Breaks = ["scalablelux"] } };
            var options = await evaluate(ModBundles.Performance, [sable]);

            Assert.Equal(ModBundles.Conflicting, (await find(options, "scalablelux")).State);
            Assert.Equal("Sable", (await find(options, "scalablelux")).Conflict);
            Assert.Equal(ModBundles.Available, (await find(options, "lithium")).State);
        }

        [Fact]
        public async Task CatalogsAreConsistentAndServerModsStayOut()
        {
            foreach (var bundle in new[] { ModBundles.Performance, ModBundles.Recommended })
            {
                var seen = new HashSet<string>();
                foreach (var definition in await _bundles.Catalog(bundle))
                {
                    Assert.All(definition.Requires, required => Assert.Contains(required, seen));
                    Assert.True(seen.Add(definition.Key));
                    Assert.NotEmpty(definition.ProjectIds);
                }
            }

            var all = (await _bundles.Catalog(ModBundles.Performance)).Concat(await _bundles.Catalog(ModBundles.Recommended)).SelectMany(definition => definition.ProjectIds);
            Assert.DoesNotContain("VSNURh3q", all);
            Assert.DoesNotContain("wnEe9KBa", all);
            await Assert.ThrowsAsync<AxoException>(async () => await _bundles.Catalog("unknown"));
        }
    }
}
