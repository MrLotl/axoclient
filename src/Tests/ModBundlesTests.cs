using AxoClient.Common;
using AxoClient.Content;
using AxoClient.DataModel.Content;

namespace AxoClient.Tests
{
    public class ModBundlesTests
    {
        private readonly ModBundles _bundles = new TestServices().Create<ModBundles>();

        private ContentVersion version(string projectId) =>
            new("modrinth", projectId + "-v", projectId, "1.0", "1.0", "release", DateTimeOffset.UtcNow, ["1.21.4"], ["fabric"], [], []);

        /// <summary>Für jede Mod des Bündels eine Version, außer für die genannten Schlüssel.</summary>
        private Dictionary<string, ContentVersion?> versionsExcept(string bundle, params string[] missing) =>
            _bundles.Catalog(bundle).ToDictionary(definition => definition.Key,
                definition => missing.Contains(definition.Key) ? null : version(definition.ProjectIds[0]));

        private IReadOnlyList<BundleModOption> evaluate(string bundle, List<ContentEntry> mods, params string[] missing) =>
            _bundles.Evaluate(_bundles.Catalog(bundle), mods, versionsExcept(bundle, missing), new Dictionary<string, ContentProject>());

        private BundleModOption find(IReadOnlyList<BundleModOption> options, string key) =>
            options.Single(option => option.Key == key);

        [Fact]
        public void EmptyInstanceGetsEverythingThatHasAVersion()
        {
            var options = evaluate(ModBundles.Performance, [], "krypton");

            Assert.Equal(_bundles.Catalog(ModBundles.Performance).Count, options.Count);
            Assert.Equal(ModBundles.Available, find(options, "sodium").State);
            Assert.Equal("AANobbMI-v", find(options, "sodium").VersionId);
            Assert.True(find(options, "sodium").Preselected);
            Assert.Equal(ModBundles.Unavailable, find(options, "krypton").State);
            Assert.False(find(options, "krypton").Preselected);
        }

        [Fact]
        public void EquivalentModsCountAsInstalledAndDisabledOnesAreFound()
        {
            var mods = new List<ContentEntry>
            {
                new() { File = "embeddium.jar", Name = "Embeddium", Meta = new ModMetadata { ModId = "embeddium" } },
                new() { File = "lithium.jar", Name = "Lithium", ProjectId = "gvQqBUqZ", Enabled = false }
            };

            var options = evaluate(ModBundles.Performance, mods);

            Assert.Equal(ModBundles.Installed, find(options, "sodium").State);
            Assert.Equal(ModBundles.Disabled, find(options, "lithium").State);
            Assert.Equal("lithium.jar", find(options, "lithium").File);
        }

        [Fact]
        public void OptiFineBlocksSodiumAndEverythingThatNeedsIt()
        {
            var mods = new List<ContentEntry> { new() { File = "OptiFine_1.21.4_HD_U_J3.jar", Name = "OptiFine" } };

            var performance = evaluate(ModBundles.Performance, mods);
            var recommended = evaluate(ModBundles.Recommended, mods);

            Assert.Equal(ModBundles.Conflicting, find(performance, "sodium").State);
            Assert.Equal("OptiFine", find(performance, "sodium").Conflict);
            Assert.Equal(ModBundles.Conflicting, find(performance, "sodiumextra").State);
            Assert.Equal(ModBundles.Available, find(performance, "lithium").State);
            Assert.Equal(ModBundles.Conflicting, find(recommended, "iris").State);
        }

        [Fact]
        public void ModsThatNeedAnUnavailableModAreUnavailableToo()
        {
            var options = evaluate(ModBundles.Performance, [], "sodium");

            Assert.Equal(ModBundles.Unavailable, find(options, "sodiumoptions").State);
            Assert.Equal(ModBundles.Available, find(options, "entityculling").State);
        }

        [Fact]
        public void DistantHorizonsAndVoxyExcludeEachOther()
        {
            var options = evaluate(ModBundles.Recommended, []);

            Assert.Equal(["voxy"], find(options, "distanthorizons").Excludes);
            Assert.Equal(["distanthorizons"], find(options, "voxy").Excludes);
            Assert.Empty(find(options, "jei").Excludes);

            var withDistantHorizons = evaluate(ModBundles.Recommended,
                [new ContentEntry { File = "dh.jar", Name = "Distant Horizons", ProjectId = "uCdwusMi" }]);
            Assert.Equal(ModBundles.Installed, find(withDistantHorizons, "distanthorizons").State);
            Assert.Equal(ModBundles.Conflicting, find(withDistantHorizons, "voxy").State);
        }

        [Fact]
        public void ModsThatAnInstalledModRejectsAreNotOffered()
        {
            var sable = new ContentEntry { File = "sable.jar", Name = "Sable", Meta = new ModMetadata { ModId = "sable", Breaks = ["scalablelux"] } };
            var options = evaluate(ModBundles.Performance, [sable]);

            Assert.Equal(ModBundles.Conflicting, find(options, "scalablelux").State);
            Assert.Equal("Sable", find(options, "scalablelux").Conflict);
            Assert.Equal(ModBundles.Available, find(options, "lithium").State);
        }

        [Fact]
        public void CatalogsAreConsistentAndServerModsStayOut()
        {
            foreach (var bundle in new[] { ModBundles.Performance, ModBundles.Recommended })
            {
                var seen = new HashSet<string>();
                foreach (var definition in _bundles.Catalog(bundle))
                {
                    Assert.All(definition.Requires, required => Assert.Contains(required, seen));
                    Assert.True(seen.Add(definition.Key));
                    Assert.NotEmpty(definition.ProjectIds);
                }
            }

            // C2ME und VMP müssen auf den Server, gehören also in kein Client-Bündel
            var all = _bundles.Catalog(ModBundles.Performance).Concat(_bundles.Catalog(ModBundles.Recommended)).SelectMany(definition => definition.ProjectIds);
            Assert.DoesNotContain("VSNURh3q", all);
            Assert.DoesNotContain("wnEe9KBa", all);
            Assert.Throws<AxoException>(() => _bundles.Catalog("unknown"));
        }
    }
}
