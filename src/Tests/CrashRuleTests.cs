using System.IO.Compression;
using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Launch;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;

namespace AxoClient.Tests
{
    public class CrashRuleTests
    {
        private async Task<CrashAnalysis> analyze(string log, ContentDocument? content = null) =>
            await (await new TestServices().Get<ICrashAnalyzer>()).Analyze(new CrashInput(1, null, null, log, null), content);

        private Task<ContentEntry> mod(string file, string name, string id) => Task.FromResult<ContentEntry>(new()
        {
            File = file,
            Name = name,
            Enabled = true,
            Meta = new ModMetadata { ModId = id }
        });

        [Fact]
        public async Task FabricJavaRequirementIsWrongJavaNotModConflict()
        {
            var result = await analyze(string.Join('\n',
                "Incompatible mods found!",
                "net.fabricmc.loader.impl.FormattedException: Some of your mods are incompatible with the game or each other!",
                " - Mod 'Minecraft' (minecraft) 1.21.4 requires version 21 or later of mod 'OpenJDK 64-Bit Server VM' (java), but only the wrong version is present: 17!"));
            Assert.Equal("wrongJavaFabric", result.RuleId);
            Assert.Equal("crash.cause.wrongJava", result.Cause.Code);
            Assert.Equal(["javaAuto"], result.Actions);
        }

        [Fact]
        public async Task FabricModInNeoForgeNamesTheFile()
        {
            var content = new ContentDocument { Mods = [await mod("sodium-fabric-0.6.jar", "Sodium", "sodium"), await mod("jei.jar", "JEI", "jei")] };
            var result = await analyze("[main/ERROR] [net.neoforged.fml.loading.moddiscovery.ModDiscoverer/]: File mods\\sodium-fabric-0.6.jar is a Fabric mod and cannot be loaded", content);
            Assert.Equal("wrongLoaderMod", result.RuleId);
            Assert.Equal("sodium-fabric-0.6.jar", result.ConfigFile);
            Assert.Equal(["Sodium"], result.Suspects.Select(suspect => suspect.Name).ToArray());
            Assert.Contains("disableMod", result.Actions);
        }

        [Fact]
        public async Task ForgeMissingDependencyBlamesTheRequestingMod()
        {
            var content = new ContentDocument { Mods = [await mod("rei.jar", "Roughly Enough Items", "roughlyenoughitems"), await mod("jei.jar", "JEI", "jei")] };
            var result = await analyze(string.Join('\n',
                "Missing or unsupported mandatory dependencies:",
                "\tMod ID: 'architectury', Requested by: 'roughlyenoughitems', Expected range: '[13.0.0,)', Actual version: '[MISSING]'"), content);
            Assert.Equal("forgeMissingDependency", result.RuleId);
            Assert.Equal(["Roughly Enough Items"], result.Suspects.Select(suspect => suspect.Name).ToArray());
            Assert.Equal("checkMods", result.Actions[0]);
        }

        [Fact]
        public async Task NewerNeoForgeDependencyMessageFindsModByName()
        {
            var content = new ContentDocument { Mods = [await mod("create.jar", "Create", "create")] };
            var result = await analyze("Mod Create requires Flywheel 1.0.0 or above\nCurrently, Flywheel is not installed", content);
            Assert.Equal("forgeMissingDependency", result.RuleId);
            Assert.Equal(["Create"], result.Suspects.Select(suspect => suspect.Name).ToArray());
        }

        [Theory]
        [InlineData("java.io.IOException: No space left on device")]
        [InlineData("java.io.IOException: There is not enough space on the disk")]
        [InlineData("java.io.IOException: Auf dem Datenträger ist nicht genügend Speicherplatz verfügbar")]
        public async Task DiskFullOffersCleanup(string log)
        {
            var result = await analyze(log);
            Assert.Equal("diskFull", result.RuleId);
            Assert.Equal(["cleanCache"], result.Actions);
        }

        [Fact]
        public async Task CorruptWorldPointsToBackups()
        {
            var result = await analyze("[Server thread/ERROR]: Exception reading C:\\x\\saves\\Neue Welt\\level.dat\njava.util.zip.ZipException: invalid distance too far back");
            Assert.Equal("worldCorrupt", result.RuleId);
            Assert.Equal(["openWorlds"], result.Actions);
        }
    }

    public class WorldBackupAllTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "axo-backup-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [Fact]
        public async Task BacksUpEveryWorldButSkipsOtherFolders()
        {
            var services = new TestServices(_root);
            var paths = services.Paths;
            var saves = Path.Combine(paths.GameDirectory("inst1"), "saves");
            foreach (var world in new[] { "Welt A", "Welt B" })
            {
                Directory.CreateDirectory(Path.Combine(saves, world, "region"));
                await File.WriteAllTextAsync(Path.Combine(saves, world, "level.dat"), "x");
                await File.WriteAllTextAsync(Path.Combine(saves, world, "region", "r.0.0.mca"), world);
            }
            Directory.CreateDirectory(Path.Combine(saves, "kein-level-dat"));

            IWorldManager manager = await services.Get<IWorldManager>();
            var count = await manager.BackupAll("inst1", new JobContext());

            Assert.Equal(2, count);
            var backups = await manager.ListBackups("inst1");
            Assert.Equal(2, backups.Count);
            Assert.Equal(["Welt A", "Welt B"], backups.Select(backup => backup.World).Order());

            using var zip = ZipFile.OpenRead(Path.Combine(await paths.InstanceBackups("inst1"), backups.Single(backup => backup.File.StartsWith("Welt A")).File));
            Assert.Contains(zip.Entries, zipEntry => zipEntry.FullName == "Welt A/region/r.0.0.mca");
        }

        [Fact]
        public async Task NoWorldsMeansNoBackup()
        {
            IWorldManager manager = await new TestServices(_root).Get<IWorldManager>();
            Assert.Equal(0, await manager.BackupAll("inst1", new JobContext()));
        }
    }
}
