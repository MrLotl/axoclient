using AxoClient.Content;
using AxoClient.DataModel.Content;

namespace AxoClient.Tests
{
    public class PerformanceModsTests
    {
        private readonly PerformanceMods _performanceMods = new TestServices().Create<PerformanceMods>();

        private ContentVersion version(string projectId) =>
            new("modrinth", projectId + "-v", projectId, "1.0", "1.0", "release", DateTimeOffset.UtcNow, ["1.21.4"], ["fabric"], [], []);

        /// <summary>Für jede Paket-Mod eine Version, außer für die genannten Schlüssel.</summary>
        private Dictionary<string, ContentVersion?> versionsExcept(params string[] missing) =>
            _performanceMods.Catalog.ToDictionary(definition => definition.Key,
                definition => missing.Contains(definition.Key) ? null : version(definition.ProjectIds[0]));

        private PerformanceModOption find(IReadOnlyList<PerformanceModOption> options, string key) =>
            options.Single(option => option.Key == key);

        [Fact]
        public void EmptyInstanceGetsEverythingThatHasAVersion()
        {
            var options = _performanceMods.Evaluate([], versionsExcept("c2me"), new Dictionary<string, ContentProject>());

            Assert.Equal(_performanceMods.Catalog.Count, options.Count);
            Assert.Equal(PerformanceMods.Available, find(options, "sodium").State);
            Assert.Equal("AANobbMI-v", find(options, "sodium").VersionId);
            Assert.Equal(PerformanceMods.Unavailable, find(options, "c2me").State);
            Assert.Equal(PerformanceMods.Core, find(options, "lithium").Group);
        }

        [Fact]
        public void EquivalentModsCountAsInstalledAndDisabledOnesAreFound()
        {
            var mods = new List<ContentEntry>
            {
                new() { File = "embeddium.jar", Name = "Embeddium", Meta = new ModMetadata { ModId = "embeddium" } },
                new() { File = "lithium.jar", Name = "Lithium", ProjectId = "gvQqBUqZ", Enabled = false }
            };

            var options = _performanceMods.Evaluate(mods, versionsExcept(), new Dictionary<string, ContentProject>());

            Assert.Equal(PerformanceMods.Installed, find(options, "sodium").State);
            Assert.Equal(PerformanceMods.Disabled, find(options, "lithium").State);
            Assert.Equal("lithium.jar", find(options, "lithium").File);
        }

        [Fact]
        public void OptiFineBlocksSodiumAndEverythingThatNeedsIt()
        {
            var mods = new List<ContentEntry> { new() { File = "OptiFine_1.21.4_HD_U_J3.jar", Name = "OptiFine" } };

            var options = _performanceMods.Evaluate(mods, versionsExcept(), new Dictionary<string, ContentProject>());

            Assert.Equal(PerformanceMods.Conflicting, find(options, "sodium").State);
            Assert.Equal("OptiFine", find(options, "sodium").Conflict);
            Assert.Equal(PerformanceMods.Conflicting, find(options, "sodiumextra").State);
            Assert.Equal(PerformanceMods.Conflicting, find(options, "iris").State);
            Assert.Equal(PerformanceMods.Available, find(options, "lithium").State);
        }

        [Fact]
        public void ModsThatNeedAnUnavailableModAreUnavailableToo()
        {
            var options = _performanceMods.Evaluate([], versionsExcept("sodium"), new Dictionary<string, ContentProject>());

            Assert.Equal(PerformanceMods.Unavailable, find(options, "sodiumoptions").State);
            Assert.Equal(PerformanceMods.Available, find(options, "entityculling").State);
        }

        [Fact]
        public void CatalogKeysAreUniqueAndRequirementsComeFirst()
        {
            var seen = new HashSet<string>();
            foreach (var definition in _performanceMods.Catalog)
            {
                Assert.All(definition.Requires, required => Assert.Contains(required, seen));
                Assert.True(seen.Add(definition.Key));
                Assert.NotEmpty(definition.ProjectIds);
            }
        }
    }
}
