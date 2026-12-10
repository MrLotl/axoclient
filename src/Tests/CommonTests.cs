using System.IO.Abstractions.TestingHelpers;
using AxoClient.Common;
using AxoClient.DataModel.Settings;
using AxoClient.Settings;
using AxoClient.Settings.Contract;
using AxoClient.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Tests
{
    public sealed class TestDoc : IVersionedDocument
    {
        public int FormatVersion { get; set; }
        public string Name { get; set; } = "";
        public int Count { get; set; }
    }

    public class JsonStoreTests
    {
        private const string Path = @"C:\data\doc.json";

        [Fact]
        public async Task MissingFileGivesDefaults()
        {
            var store = new JsonStore<TestDoc>(new MockFileSystem(), Path, new JsonHelper(), new AppLog(new LogRedactor()));
            var document = await store.Load();
            Assert.Equal("", document.Name);
        }

        [Fact]
        public async Task SaveAndLoadRoundTrip()
        {
            var fileSystem = new MockFileSystem();
            var store = new JsonStore<TestDoc>(fileSystem, Path, new JsonHelper(), new AppLog(new LogRedactor()));
            await store.Save(new TestDoc { Name = "Survival", Count = 3 });
            var document = await new JsonStore<TestDoc>(fileSystem, Path, new JsonHelper(), new AppLog(new LogRedactor())).Load();
            Assert.Equal("Survival", document.Name);
            Assert.Equal(3, document.Count);
            Assert.False(fileSystem.File.Exists(Path + ".tmp"));
        }

        [Fact]
        public async Task BrokenFileIsMovedAside()
        {
            var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData> { [Path] = new("{ kaputt") });
            var store = new JsonStore<TestDoc>(fileSystem, Path, new JsonHelper(), new AppLog(new LogRedactor()));
            var document = await store.Load();
            Assert.NotNull(document);
            Assert.True(store.RecoveredFromBrokenFile);
        }

        [Fact]
        public async Task MigrationsRunInOrder()
        {
            var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData>
            {
                [Path] = new("""{ "formatVersion": 1, "title": "Alt" }""")
            });
            var store = new JsonStore<TestDoc>(fileSystem, Path, new JsonHelper(), new AppLog(new LogRedactor()), 2, [new JsonMigration(1, jsonObject =>
            {
                jsonObject["name"] = jsonObject["title"]?.GetValue<string>();
                jsonObject.Remove("title");
            })]);
            var document = await store.Load();
            Assert.Equal("Alt", document.Name);
            Assert.Equal(2, document.FormatVersion);
        }
    }

    public class LogRedactorTests : IAsyncLifetime
    {
        private ILogRedactor _logRedactor = null!;
        public async Task InitializeAsync()
        {
            var services = new TestServices();
            _logRedactor = await services.Get<ILogRedactor>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Fact]
        public Task RemovesAccessToken()
        {
            var text = _logRedactor.Redact("java --accessToken eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjMifQ.abcDEF123 --version 1.21");
            Assert.DoesNotContain("eyJhbGci", text);
            Assert.Contains("--version 1.21", text);
            return Task.CompletedTask;
        }

        [Fact]
        public Task RemovesBearerToken()
        {
            Assert.DoesNotContain("secret123", _logRedactor.Redact("Authorization: Bearer secret123"));
            return Task.CompletedTask;
        }

        [Fact]
        public async Task SharingHidesUuidIpAndName()
        {
            await _logRedactor.RegisterPlayerName("Granulator444");
            var text = await _logRedactor.RedactForSharing(
                "Granulator444 (069a79f4-44e9-4726-a5be-fca90e38aaf5) joined from 84.12.3.4, local 127.0.0.1");
            Assert.DoesNotContain("Granulator444", text);
            Assert.DoesNotContain("069a79f4", text);
            Assert.DoesNotContain("84.12.3.4", text);
            Assert.Contains("127.0.0.1", text);
        }

        [Fact]
        public async Task NameInsideLongerWordStays()
        {
            await _logRedactor.RegisterPlayerName("Steve");
            Assert.Contains("Steven", await _logRedactor.RedactForSharing("Steven"));
        }
    }

    public class PathGuardTests : IAsyncLifetime
    {
        private IPathGuard _pathGuard = null!;
        public async Task InitializeAsync()
        {
            var services = new TestServices();
            _pathGuard = await services.Get<IPathGuard>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Theory]
        [InlineData(@"..\evil.txt")]
        [InlineData(@"a\..\..\evil.txt")]
        [InlineData(@"C:\Windows\system32")]
        public Task RejectsEscapes(string relative)
        {
            Assert.Null(_pathGuard.SafeCombine(@"C:\base", relative));
            return Task.CompletedTask;
        }

        [Fact]
        public Task AllowsNestedPaths()
        {
            Assert.Equal(@"C:\base\mods\a.jar", _pathGuard.SafeCombine(@"C:\base", @"mods\a.jar"));
            return Task.CompletedTask;
        }

        [Fact]
        public async Task PrefixIsNotInside()
        {
            Assert.False(await _pathGuard.IsInside(@"C:\base", @"C:\base2\file"));
            Assert.True(await _pathGuard.IsInside(@"C:\base", @"C:\base\file"));
        }

        [Theory]
        [InlineData("welt.zip", true)]
        [InlineData("con", false)]
        [InlineData("a/b", false)]
        [InlineData("..", false)]
        [InlineData("", false)]
        public Task SafeFileNames(string name, bool expected)
        {
            Assert.Equal(expected, _pathGuard.IsSafeFileName(name));
            return Task.CompletedTask;
        }
    }

    public class TextTests : IAsyncLifetime
    {
        private ITextHelper _textHelper = null!;
        public async Task InitializeAsync()
        {
            var services = new TestServices();
            _textHelper = await services.Get<ITextHelper>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Fact]
        public async Task NewIdIsValidSlug()
        {
            var id = await _textHelper.NewId("Mein Überleben!");
            Assert.True(_textHelper.IsValidId(id));
            Assert.StartsWith("mein-", id);
        }

        [Theory]
        [InlineData("../x", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        [InlineData("survival-1a2b", true)]
        public Task IdValidation(string? id, bool expected)
        {
            Assert.Equal(expected, _textHelper.IsValidId(id));
            return Task.CompletedTask;
        }

        [Fact]
        public async Task CleanTrimsAndCuts()
        {
            Assert.Equal("abc", await _textHelper.Clean("  abc\u0000 ", 10));
            Assert.Equal(3, (await _textHelper.Clean("abcdef", 3)).Length);
        }
    }

    public class AppearanceTests : IAsyncLifetime
    {
        private IAppearance _appearance = null!;
        public async Task InitializeAsync()
        {
            var services = new TestServices();
            _appearance = await services.Get<IAppearance>();
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Fact]
        public async Task OldCustomBecomesSavedGradient()
        {
            var appearanceSettings = new AppearanceSettings { Preset = "custom", Accent = new AccentGradient("#112233", "#445566", 90) };
            await _appearance.Validate(appearanceSettings);
            var saved = Assert.Single(appearanceSettings.CustomGradients);
            Assert.Equal(Appearance.CustomPrefix + saved.Id, appearanceSettings.Preset);
            Assert.Equal(new AccentGradient("#112233", "#445566", 90), appearanceSettings.Accent);
        }

        [Fact]
        public async Task AccentFollowsSelectedCustomGradient()
        {
            var appearanceSettings = new AppearanceSettings
            {
                Preset = "custom:abc",
                Accent = new AccentGradient("#000000", "#000000", 0),
                CustomGradients = [new CustomGradient("abc", "#ff0000", "#00ff00", 400), new CustomGradient("bad", "red", "#00ff00", 0)]
            };
            await _appearance.Validate(appearanceSettings);
            Assert.Single(appearanceSettings.CustomGradients);
            Assert.Equal(new AccentGradient("#ff0000", "#00ff00", 360), appearanceSettings.Accent);
        }

        [Fact]
        public async Task MissingCustomGradientFallsBackToAxo()
        {
            var appearanceSettings = new AppearanceSettings { Preset = "custom:gone" };
            await _appearance.Validate(appearanceSettings);
            Assert.Equal("axo", appearanceSettings.Preset);
            Assert.Equal(_appearance.Presets["axo"], appearanceSettings.Accent);
        }
    }

    public class EmoteOptionTests : IAsyncLifetime
    {
        private EmoteLibrary _emotes = null!;

        public async Task InitializeAsync()
        {
            _emotes = (EmoteLibrary)(await new TestServices().Get<IEmoteLibrary>());
        }

        public Task DisposeAsync() => Task.CompletedTask;

        private Task<System.Text.Json.Nodes.JsonObject> parse(string json) =>
            Task.FromResult((System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(json)!);

        [Fact]
        public async Task BedrockArmsOnlyWithLoop()
        {
            var animation = await parse("""{"animations":{"a":{"loop":true,"bones":{"right_arm":{},"head":{}}}}}""");
            Assert.Equal((true, true), await _emotes.Detect(animation));
        }

        [Fact]
        public async Task BedrockWithLegsIsNotMoving()
        {
            var animation = await parse("""{"animations":{"a":{"loop":"hold_on_last_frame","bones":{"leftLeg":{}}}}}""");
            Assert.Equal((true, false), await _emotes.Detect(animation));
        }

        [Fact]
        public async Task EmotecraftLoopAsString()
        {
            var animation = await parse("""{"emote":{"isLoop":"true","moves":[{"tick":0,"rightArm":{"pitch":1}}]}}""");
            Assert.Equal((true, true), await _emotes.Detect(animation));
        }

        [Fact]
        public async Task ApplyLoopKeepsHoldAndRemovesWhenOff()
        {
            var hold = await parse("""{"animations":{"a":{"loop":"hold_on_last_frame"}}}""");
            await _emotes.ApplyLoop(hold, true);
            Assert.Equal("hold_on_last_frame", hold["animations"]!["a"]!["loop"]!.GetValue<string>());

            var plain = await parse("""{"animations":{"a":{}}}""");
            await _emotes.ApplyLoop(plain, true);
            Assert.True(plain["animations"]!["a"]!["loop"]!.GetValue<bool>());
            await _emotes.ApplyLoop(plain, false);
            Assert.Null(plain["animations"]!["a"]!["loop"]);
        }
    }
}
