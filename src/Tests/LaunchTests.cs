using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Launch;
using AxoClient.Game;
using AxoClient.Game.Contract;
using AxoClient.Launch.Contract;

namespace AxoClient.Tests
{
    public class VersionRangeTests : IAsyncLifetime
    {
        private IVersionRange _versionRange = null!;
        public async Task InitializeAsync()
        {
            var services = new TestServices();
            _versionRange = await services.Get<IVersionRange>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Theory]
        [InlineData("1.21.1", ">=1.21", true)]
        [InlineData("1.20.4", ">=1.21", false)]
        [InlineData("1.21.4", ">=1.21 <1.21.5", true)]
        [InlineData("1.21.5", ">=1.21 <1.21.5", false)]
        [InlineData("1.20.1", "1.20.1 || 1.21", true)]
        [InlineData("1.21.1", "[1.21,1.22)", true)]
        [InlineData("1.22", "[1.21,1.22)", false)]
        [InlineData("47.2.0", "[47,)", true)]
        [InlineData("1.21", "", true)]
        [InlineData("1.21", null, true)]
        [InlineData("1.21.4", ">= 1.21.2", true)]
        [InlineData("1.21.1", ">= 1.21.2", false)]
        [InlineData("1.21.4", ">= 1.21 < 1.22", true)]
        public Task Satisfies(string version, string? range, bool expected)
        {
            Assert.Equal(expected, _versionRange.Satisfies(version, range));
            return Task.CompletedTask;
        }

        [Theory]
        [InlineData("1.21.10", "1.21.9")]
        [InlineData("1.21", "1.20.6")]
        [InlineData("0.16.5", "0.16.5-beta.1")]
        public Task CompareOrdersNewerFirst(string newer, string older)
        {
            Assert.True(_versionRange.Compare(newer, older) > 0);
            Assert.True(_versionRange.Compare(older, newer) < 0);
            return Task.CompletedTask;
        }
    }

    public class CrashAnalyzerTests : IAsyncLifetime
    {
        private ICrashAnalyzer _crashAnalyzer = null!;
        public async Task InitializeAsync()
        {
            var services = new TestServices();
            _crashAnalyzer = await services.Get<ICrashAnalyzer>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        private Task<CrashInput> log(string text) => Task.FromResult<CrashInput>(new(1, null, null, text, null));

        [Fact]
        public async Task EmbeddedRulesLoadAndCompile()
        {
            ICrashAnalyzer analyzer = await new TestServices().Get<ICrashAnalyzer>();
            Assert.NotEmpty(analyzer.Rules);
            Assert.All(analyzer.Rules, crashRule => Assert.False(string.IsNullOrEmpty(crashRule.Cause)));
        }

        [Fact]
        public Task ClientRuleIdsAreUnique()
        {
            var ids = _crashAnalyzer.LoadEmbeddedRules().Rules.Where(rule => !rule.Server).Select(rule => rule.Id).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());
            return Task.CompletedTask;
        }

        [Fact]
        public async Task DetectsOutOfMemory()
        {
            var result = await (await new TestServices().Get<ICrashAnalyzer>()).Analyze(await log("Exception in thread \"main\" java.lang.OutOfMemoryError: Java heap space"), null);
            Assert.True(result.KnownCause);
            Assert.Equal("outOfMemory", result.RuleId);
            Assert.Contains("increaseRam", result.Actions);
        }

        [Fact]
        public async Task UnknownCauseStaysUnknown()
        {
            var result = await (await new TestServices().Get<ICrashAnalyzer>()).Analyze(await log("Etwas völlig Unbekanntes ist passiert"), null);
            Assert.False(result.KnownCause);
            Assert.Null(result.RuleId);
        }
    }

    public class RepairIssueTests : IAsyncLifetime
    {
        private ILaunchPipeline _pipeline = null!;

        public async Task InitializeAsync()
        {
            _pipeline = await new TestServices().Get<ILaunchPipeline>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        private Task<CheckResult> result(string check, Severity severity, string? key = null) =>
            Task.FromResult<CheckResult>(new(check, severity, new TextRef("x"), [], Key: key));

        [Fact]
        public async Task SetupStepsAreNoRepair()
        {
            var document = new ContentDocument();
            Assert.False(await _pipeline.IsRepairIssue(await result("joinRelay", Severity.AutoFix), document));
            Assert.False(await _pipeline.IsRepairIssue(await result("unknownFiles", Severity.AutoFix), document));
            Assert.False(await _pipeline.IsRepairIssue(await result("compat", Severity.AutoFix), document));
            Assert.False(await _pipeline.IsRepairIssue(await result("memory", Severity.Warning, "ram-not-free"), document));
            Assert.False(await _pipeline.IsRepairIssue(await result("compat", Severity.Ok), document));
        }

        [Fact]
        public async Task RealProblemsCount()
        {
            var document = new ContentDocument();
            Assert.True(await _pipeline.IsRepairIssue(await result("contentFiles", Severity.AutoFix), document));
            Assert.True(await _pipeline.IsRepairIssue(await result("duplicate", Severity.Blocker), document));
            Assert.True(await _pipeline.IsRepairIssue(await result("compat", Severity.Warning, "version-mismatch:x@1"), document));
        }

        [Fact]
        public async Task SilencedWarningsAreHidden()
        {
            var document = new ContentDocument();
            document.IgnoredWarnings.Add("version-mismatch:x@1");
            Assert.False(await _pipeline.IsRepairIssue(await result("compat", Severity.Warning, "version-mismatch:x@1"), document));
        }

        [Fact]
        public async Task ModBlockersCanBeIgnoredButNotJava()
        {
            var document = new ContentDocument();
            document.IgnoredWarnings.Add("breaks:sable@1:scalablelux");
            document.IgnoredWarnings.Add("java-missing");

            Assert.True(await _pipeline.CanIgnore(await result("compat", Severity.Blocker, "breaks:sable@1:scalablelux")));
            Assert.False(await _pipeline.IsRepairIssue(await result("compat", Severity.Blocker, "breaks:sable@1:scalablelux"), document));
            Assert.False(await _pipeline.CanIgnore(await result("compat", Severity.Blocker)));
            Assert.False(await _pipeline.CanIgnore(await result("java", Severity.Blocker, "java-missing")));
            Assert.True(await _pipeline.IsRepairIssue(await result("java", Severity.Blocker, "java-missing"), document));
        }
    }

    public class AxoModInstallerTests
    {
        [Fact]
        public async Task EmbeddedJarsMatchLoaderAndManifest()
        {
            var installer = new AxoModInstaller(new TextHelper(), new AppInfo(), new JsonHelper());
            foreach (var (loader, versions) in installer.VersionsByLoader)
            {
                foreach (var version in versions)
                {
                    var entry = await installer.Find(version, Enum.Parse<LoaderType>(loader, true));
                    Assert.NotNull(entry);
                    var bytes = await installer.ReadJar(entry, CancellationToken.None);
                    using var jar = new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
                    Assert.NotNull(jar.GetEntry(loader == "forge" ? "META-INF/mods.toml" : "fabric.mod.json"));
                }
            }

            Assert.Contains("1.20.1", installer.VersionsByLoader["forge"]);
            Assert.Contains("1.20.1", installer.VersionsByLoader["fabric"]);
            Assert.Null(await installer.Find("1.20.1", LoaderType.NeoForge));
            Assert.Null(await installer.Find("1.20.1", LoaderType.Vanilla));
            Assert.Equal((await installer.Find("1.20.1", LoaderType.Fabric))?.File,
                (await installer.Find("1.20.1", LoaderType.Quilt))?.File);
        }

        [Fact]
        public async Task ReplacesJarWhenContentDiffers()
        {
            var path = Path.Combine(Path.GetTempPath(), $"axomod-{Guid.NewGuid():N}.jar");
            File.WriteAllBytes(path, [1, 2, 3]);
            try
            {
                var sameHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(new byte[] { 1, 2, 3 })).ToLowerInvariant();
                IAxoModInstaller installer = new AxoModInstaller(typeof(AxoModInstallerTests).Assembly, new TextHelper(), new AppInfo(), new JsonHelper());
                Assert.True(await installer.IsCurrent(new AxoModEntry { File = "x.jar", Sha256 = sameHash }, path));
                Assert.False(await installer.IsCurrent(new AxoModEntry { File = "x.jar", Sha256 = new string('0', 64) }, path));
                Assert.False(await installer.IsCurrent(new AxoModEntry { File = "x.jar", Sha256 = sameHash }, path + ".missing"));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    public class ContainerJarTests : IAsyncLifetime
    {
        private IModMetadataReader _modMetadataReader = null!;
        public async Task InitializeAsync()
        {
            var services = new TestServices();
            _modMetadataReader = await services.Get<IModMetadataReader>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        private Task<byte[]> createZip(params (string Name, byte[] Data)[] files)
        {
            using var buffer = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(buffer, System.IO.Compression.ZipArchiveMode.Create, true))
            {
                foreach (var (name, data) in files)
                {
                    using (var stream = zip.CreateEntry(name).Open())
                    {
                        stream.Write(data);
                    }
                }
            }

            return Task.FromResult(buffer.ToArray());
        }

        [Fact]
        public async Task ContainerJarProvidesNestedModIds()
        {
            var inner = await createZip(("META-INF/neoforge.mods.toml", System.Text.Encoding.UTF8.GetBytes("[[mods]]\nmodId=\"kotlinforforge\"\n")));
            var outer = await createZip(("META-INF/jarjar/kffmod.jar", inner));
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(outer));
            var result = await _modMetadataReader.Read(zip);
            Assert.NotNull(result);
            Assert.Contains("kotlinforforge", result!.Meta.Provides);
        }
    }

    public class MultiLoaderJarTests : IAsyncLifetime
    {
        private IModMetadataReader _modMetadataReader = null!;
        public async Task InitializeAsync()
        {
            var services = new TestServices();
            _modMetadataReader = await services.Get<IModMetadataReader>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        private Task<System.IO.Compression.ZipArchive> createJar(params (string Name, string Text)[] files)
        {
            var buffer = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(buffer, System.IO.Compression.ZipArchiveMode.Create, true))
            {
                foreach (var (name, text) in files)
                {
                    using (var stream = zip.CreateEntry(name).Open())
                    {
                        stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
                    }
                }
            }

            buffer.Position = 0;
            return Task.FromResult(new System.IO.Compression.ZipArchive(buffer));
        }

        [Fact]
        public async Task KnowsAllLoadersAndReadsPreferredOne()
        {
            (string, string)[] files =
            [
                ("fabric.mod.json", "{\"id\":\"collective\",\"depends\":{\"minecraft\":\"1.21.1\"}}"),
                ("META-INF/neoforge.mods.toml", "[[mods]]\nmodId=\"collective\"\n[[dependencies.collective]]\nmodId=\"minecraft\"\nversionRange=\"[1.21.1]\"\n")
            ];
            using var plain = await createJar(files);
            var fabricFirst = (await _modMetadataReader.Read(plain))!;
            Assert.Contains("neoforge", fabricFirst.Meta.Loaders);
            Assert.Contains("fabric", fabricFirst.Meta.Loaders);

            using var again = await createJar(files);
            var neoForge = (await _modMetadataReader.Read(again, "neoforge"))!;
            Assert.Equal("neoforge", neoForge.Meta.Loaders[0]);
            Assert.Equal("[1.21.1]", neoForge.Meta.MinecraftRange);
        }

        [Fact]
        public async Task MinecraftRangeComesFromPrimaryMod()
        {
            using var jar = await createJar(("META-INF/neoforge.mods.toml",
                "[[mods]]\nmodId=\"main\"\n[[mods]]\nmodId=\"extra\"\n" +
                "[[dependencies.main]]\nmodId=\"minecraft\"\nversionRange=\"[1.21.1,1.22)\"\n" +
                "[[dependencies.extra]]\nmodId=\"minecraft\"\nversionRange=\"[1.20.1,1.21.1)\"\n"));
            var meta = (await _modMetadataReader.Read(jar))!.Meta;
            Assert.Equal("[1.21.1,1.22)", meta.MinecraftRange);
            Assert.Contains("extra", meta.Provides);
        }
    }

    public class LooseVersionTests : IAsyncLifetime
    {
        private IVersionRange _versionRange = null!;
        public async Task InitializeAsync()
        {
            var services = new TestServices();
            _versionRange = await services.Get<IVersionRange>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Theory]
        [InlineData("1.21.1", "[1.21, 1.21.1)", true)]
        [InlineData("1.21.1", "[1.20.1,1.21.1)", true)]
        [InlineData("1.21.1", "[1.20,1.20.6]", false)]
        [InlineData("1.21.1", ">=1.21.2", true)]
        [InlineData("1.21.1", "1.20.x", false)]
        public async Task ToleratesSameLine(string version, string range, bool expected)
        {
            Assert.Equal(expected, await _versionRange.SatisfiesLoosely(version, range));
        }
    }

    public class MixinConflictTests
    {
        private Task<ContentEntry> mod(string file, string name, string id, string mixins, params string[] provides) => Task.FromResult<ContentEntry>(new()
        {
            File = file,
            Name = name,
            Enabled = true,
            Meta = new ModMetadata { ModId = id, Mixins = [mixins], Provides = [.. provides] }
        });

        [Fact]
        public async Task NamesOnlyTheConflictingModsNotEveryModInTheLog()
        {
            var log = string.Join('\n',
                "[19:35:36] [main/INFO] [mixin/]: Compatibility level set to JAVA_21 for create.mixins.json",
                "[19:35:36] [main/INFO] [mixin/]: Loaded jei.mixins.json and lithium.mixins.json",
                "[19:35:37] [main/WARN] [mixin/]: @Redirect conflict. Skipping imm_ptl.mixins.json:common.collision.MixinEntity from mod immersive_portals_core->@Redirect::redirectHandleCollisions with priority 1000, already redirected by sable.mixins.json:entity.EntityMixin from mod sable->@Redirect::sable$collideRedirect with priority 1100",
                "[19:35:37] [main/FATAL] [mixin/]: Mixin apply for mod sable failed sable.mixins.json:player_standup.PlayerMixin from mod sable -> net.minecraft.world.entity.player.Player: org.spongepowered.asm.mixin.injection.throwables.InvalidInjectionException cannot inject into Player::canPlayerFitWithinBlocksAndEntitiesWhen merged by qouteall.imm_ptl.core.mixin.common.collision.MixinPlayer_Collision with priority 1000",
                "Caused by: org.spongepowered.asm.mixin.throwables.MixinApplyError: Mixin [sable.mixins.json:player_standup.PlayerMixin from mod sable] from phase [DEFAULT] in config [sable.mixins.json] FAILED during APPLY");
            var content = new ContentDocument
            {
                Mods =
                [
                    await mod("create.jar", "Create", "create", "create.mixins.json"),
                    await mod("jei.jar", "JEI", "jei", "jei.mixins.json"),
                    await mod("lithium.jar", "Lithium", "lithium", "lithium.mixins.json"),
                    await mod("immersive_portals-6.0.7-all.jar", "Immersive Portals", "immersive_portals", "ip.mixins.json", "immersive_portals_core"),
                    await mod("sable.jar", "Sable", "sable", "sable.mixins.json")
                ]
            };
            var result = await (await new TestServices().Get<ICrashAnalyzer>()).Analyze(new CrashInput(1, null, null, log, null), content);
            Assert.Equal("mixin", result.RuleId);
            Assert.Equal(["Sable", "Immersive Portals"], result.Suspects.Select(suspect => suspect.Name).ToArray());
            Assert.Equal("crash.cause.mixinConflict", result.Cause.Code);
        }
    }
}
