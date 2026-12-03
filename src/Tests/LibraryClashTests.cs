using System.IO.Compression;
using System.Text;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Launch;
using AxoClient.DataModel.Settings;
using AxoClient.Launch.Contract;
using CmlLib.Core;

namespace AxoClient.Tests
{
    /// <summary>
    /// Zwei Mods bringen verschiedene Jars mit denselben Java-Paketen mit (More Culling: MixinSquared für NeoForge,
    /// World Portal: MixinSquared für Fabric). NeoForge bricht dann mit "Modules … export package …" ab.
    /// </summary>
    public class LibraryClashTests
    {
        private const string SharedPackage = "com.bawnorton.mixinsquared.tools";

        private ContentEntry mod(string file, string name, string id, Dictionary<string, List<string>> libraries, DateTimeOffset addedAt) => new()
        {
            File = file,
            Name = name,
            Enabled = true,
            AddedAt = addedAt,
            Meta = new ModMetadata { ModId = id, Libraries = libraries }
        };

        private ContentDocument content(DateTimeOffset now) => new()
        {
            Mods =
            [
                mod("worldportal.jar", "World Portal", "worldportal", new() { ["mixinsquared-fabric"] = [SharedPackage] }, now.AddDays(-6)),
                mod("moreculling.jar", "More Culling", "moreculling", new() { ["mixinsquared"] = [SharedPackage], ["mixinsquared-neoforge"] = ["com.bawnorton.mixinsquared.neoforge"] }, now),
                // Dieselbe Bibliothek in zwei Mods wählt NeoForge selbst aus: kein Problem
                mod("kff.jar", "Kotlin for Forge", "kotlinforforge", new() { ["kotlin-stdlib"] = ["kotlin.collections"] }, now),
                mod("klf.jar", "KotlinLangForge", "klf", new() { ["kotlin-stdlib"] = ["kotlin.collections"] }, now)
            ]
        };

        private async Task<IReadOnlyList<CheckResult>> runCompatibility(ContentDocument document, LoaderType loader)
        {
            var services = new TestServices();
            var check = services.Get<IEnumerable<ILaunchCheck>>().Single(candidate => candidate.Id == "compat");
            var context = new LaunchContext
            {
                LaunchId = "test",
                Instance = new Instance { Id = "test", Loader = new LoaderRef(loader, null), Minecraft = new MinecraftVersionRef("1.21.1", VersionType.Release) },
                Content = document,
                Settings = new LauncherSettings(),
                GamePath = new MinecraftPath(services.Paths.Root),
                GameDir = services.Paths.Root
            };
            return await check.Run(context, CancellationToken.None);
        }

        [Fact]
        public async Task NeoForgeBlocksDifferentJarsWithTheSamePackages()
        {
            var results = await runCompatibility(content(DateTimeOffset.UtcNow), LoaderType.NeoForge);

            var clash = Assert.Single(results, result => result.Key?.StartsWith("library-clash:") == true);
            Assert.Equal(Severity.Blocker, clash.Severity);
            Assert.Equal("pipeline.compat.libraryClash", clash.Message.Code);
            // Gleichstand bei den Abhängigen: die zuletzt hinzugefügte Mod abschalten, vorher lief die Instanz ja
            var primary = clash.Actions.First(action => action.Primary);
            Assert.Equal("More Culling", primary.Label.Params?["name"]);
        }

        [Fact]
        public async Task FabricLoadsDuplicatePackagesWithoutModules()
        {
            var results = await runCompatibility(content(DateTimeOffset.UtcNow), LoaderType.Fabric);

            Assert.DoesNotContain(results, result => result.Key?.StartsWith("library-clash:") == true);
        }

        [Fact]
        public void CrashNamesBothModsNewestFirst()
        {
            var log = $"java.lang.module.ResolutionException: Modules MixinSquared and mixinsquared.fabric export package {SharedPackage} to module molang.compiler";
            var result = new TestServices().Get<ICrashAnalyzer>().Analyze(new CrashInput(1, null, null, log, null), content(DateTimeOffset.UtcNow));

            Assert.Equal("libraryClash", result.RuleId);
            Assert.Equal("crash.cause.libraryClash", result.Cause.Code);
            Assert.Equal(["More Culling", "World Portal"], result.Suspects.Select(suspect => suspect.Name));
        }

        [Fact]
        public void ReaderListsPackagesOfNestedLibraries()
        {
            var inner = jar(("com/bawnorton/mixinsquared/tools/Tool.class", ""));
            var middle = jar(("META-INF/neoforge.mods.toml", "modLoader=\"javafml\"\n[[mods]]\nmodId=\"mixinsquared\"\nversion=\"0.2.0\"\n"),
                ("META-INF/jarjar/MixinSquared-0.2.0.jar", inner));
            var outer = jar(("META-INF/neoforge.mods.toml", "modLoader=\"javafml\"\n[[mods]]\nmodId=\"moreculling\"\nversion=\"1.0.11\"\n"),
                ("ca/fxco/moreculling/MoreCulling.class", ""),
                ("META-INF/jarjar/mixinsquared-neoforge-0.2.0.jar", middle));

            using var zip = new ZipArchive(new MemoryStream(outer), ZipArchiveMode.Read);
            var result = new TestServices().Get<IModMetadataReader>().Read(zip, "neoforge");

            Assert.NotNull(result);
            Assert.Equal([SharedPackage], result.Meta.Libraries["mixinsquared"]);
            Assert.DoesNotContain("ca.fxco.moreculling", result.Meta.Libraries.Values.SelectMany(packages => packages));
        }

        private byte[] jar(params (string Name, object Content)[] entries)
        {
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            {
                foreach (var (name, entryContent) in entries)
                {
                    using var stream = zip.CreateEntry(name).Open();
                    var bytes = entryContent as byte[] ?? Encoding.UTF8.GetBytes((string)entryContent);
                    stream.Write(bytes);
                }
            }
            return buffer.ToArray();
        }
    }
}
