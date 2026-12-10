using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Instances;

namespace AxoClient.Tests
{
    public class ModConfigTests : TempInstanceTest
    {
        private IModConfigManager _configs = null!;

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _configs = await Services.Get<IModConfigManager>();
        }

        private async Task<(string Id, string Game)> instance()
        {
            var created = await Instances.Create(new CreateInstanceRequest("Test", "1.21.1", LoaderType.Fabric, "0.16.0"));
            var game = Paths.GameDirectory(created.Id);
            Directory.CreateDirectory(Path.Combine(game, "config", "create"));
            await File.WriteAllTextAsync(Path.Combine(game, "config", "sodium-options.json"), """{ "quality": { "weather": "FAST" } }""");
            await File.WriteAllTextAsync(Path.Combine(game, "config", "create", "create-client.toml"), "[client]\n#Show tooltips\ntooltips = true\n");
            await File.WriteAllTextAsync(Path.Combine(game, "config", "readme.md"), "nicht anzeigen");
            return (created.Id, game);
        }

        [Fact]
        public async Task ListsOnlyConfigFiles()
        {
            var (id, _) = await instance();

            var files = await _configs.List(id, CancellationToken.None);

            Assert.Equal(["config/create/create-client.toml", "config/sodium-options.json"], files.Select(file => file.Path).Order().ToList());
            Assert.Equal("toml", files.Single(file => file.Path.EndsWith(".toml")).Format);
        }

        [Fact]
        public async Task SaveKeepsBackupAndRestoreBringsItBack()
        {
            var (id, game) = await instance();
            var original = await _configs.Read(id, "config/create/create-client.toml");

            var saved = await _configs.Save(id, original.Path, original.Text.Replace("true", "false"), original.Version);

            Assert.Contains("tooltips = false", await File.ReadAllTextAsync(Path.Combine(game, "config", "create", "create-client.toml")));
            Assert.NotEqual(original.Version, saved.Version);
            var backups = await _configs.Backups(id, original.Path);
            Assert.Single(backups);

            var restored = await _configs.Restore(id, original.Path, backups[0].Id);

            Assert.Equal(original.Text, restored.Text);
            Assert.Equal(2, (await _configs.Backups(id, original.Path)).Count);
        }

        [Fact]
        public async Task RejectsOutdatedVersion()
        {
            var (id, game) = await instance();
            var original = await _configs.Read(id, "config/sodium-options.json");
            await File.WriteAllTextAsync(Path.Combine(game, "config", "sodium-options.json"), """{ "quality": { "weather": "FANCY" } }""");

            var exception = await Assert.ThrowsAsync<AxoException>(() => _configs.Save(id, original.Path, "{}", original.Version));

            Assert.Equal("modConfig.errors.changed", exception.Text.Code);
        }

        [Fact]
        public async Task RejectsBrokenJson()
        {
            var (id, _) = await instance();
            var original = await _configs.Read(id, "config/sodium-options.json");

            var exception = await Assert.ThrowsAsync<AxoException>(() => _configs.Save(id, original.Path, "{ \"a\": ", original.Version));

            Assert.Equal("modConfig.errors.invalidJson", exception.Text.Code);
        }

        [Theory]
        [InlineData("config/../mods/x.toml")]
        [InlineData("mods/x.toml")]
        [InlineData("config/readme.md")]
        [InlineData("C:/Windows/win.ini")]
        public async Task RejectsPathsOutsideConfig(string path)
        {
            var (id, _) = await instance();

            await Assert.ThrowsAsync<AxoException>(() => _configs.Read(id, path));
        }

        [Fact]
        public async Task SearchFindsLines()
        {
            var (id, _) = await instance();

            var hits = await _configs.Search(id, "tooltip", CancellationToken.None);

            Assert.Equal(2, hits.Count);
            Assert.All(hits, hit => Assert.Equal("config/create/create-client.toml", hit.Path));
            Assert.Equal(3, hits[1].Line);
        }
    }
}
