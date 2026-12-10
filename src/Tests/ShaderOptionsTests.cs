using System.IO.Compression;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Instances;

namespace AxoClient.Tests
{
    public class ShaderOptionsTests : TempInstanceTest
    {
        private IShaderOptionsManager _shaders = null!;

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _shaders = await Services.Get<IShaderOptionsManager>();
        }

        private async Task<(string Id, string Folder)> instance()
        {
            var created = await Instances.Create(new CreateInstanceRequest("Test", "1.21.1", LoaderType.Fabric, "0.16.0"));
            var folder = await Content.Folder(created.Id, ContentType.ShaderPack);
            Directory.CreateDirectory(folder);
            var settings = """
                /*
                #define NOT_AN_OPTION
                #define DOC_EXAMPLE 1 //[1 2]
                */
                #define SHADOW
                //#define BLOOM // Glow around bright light
                #define UNUSED_TOGGLE
                #define QUALITY 2 //[1 2 3] Quality level
                const int shadowMapResolution = 2048; //[1024 2048 4096]
                #define CONSTANT_VALUE 5
                """;
            var program = """
                #ifdef SHADOW
                #endif
                #if defined BLOOM && QUALITY > 1
                #endif
                #ifdef NOT_AN_OPTION
                #endif
                """;
            var properties = """
                profile.LOW=!SHADOW QUALITY=1 shadowMapResolution=1024
                profile.HIGH=profile.LOW SHADOW QUALITY=3
                sliders=QUALITY shadowMapResolution
                screen=<profile> <empty> [LIGHT] \
                  QUALITY
                screen.LIGHT=SHADOW shadowMapResolution *
                """;
            var lang = """
                option.SHADOW=Schatten
                option.QUALITY=§aQualität
                value.QUALITY.1=Niedrig
                screen.LIGHT=Licht
                profile.LOW=Sparsam
                """;
            await using var stream = File.Create(Path.Combine(folder, "Test Pack.zip"));
            using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
            foreach (var (name, content) in new[]
            {
                ("Test Pack/shaders/lib/settings.glsl", settings),
                ("Test Pack/shaders/gbuffers.fsh", program),
                ("Test Pack/shaders/shaders.properties", properties),
                ("Test Pack/shaders/lang/de_DE.lang", lang),
                ("Test Pack/readme.txt", "#define README")
            })
            {
                await using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                await writer.WriteAsync(content);
            }

            return (created.Id, folder);
        }

        [Fact]
        public async Task ReadsOptionsMenusAndProfiles()
        {
            var (id, _) = await instance();

            var packs = await _shaders.List(id);
            var document = await _shaders.Read(id, "Test Pack.zip");

            Assert.Equal(["Test Pack.zip"], packs.Select(pack => pack.File));
            Assert.Equal(["BLOOM", "QUALITY", "SHADOW", "shadowMapResolution"], document.Options.Select(option => option.Name).Order(StringComparer.Ordinal));
            var quality = document.Options.Single(option => option.Name == "QUALITY");
            Assert.Equal(("2", "Qualität", true, "Niedrig"), (quality.Default, quality.Label, quality.Slider, quality.ValueLabels["1"]));
            Assert.Equal(["1", "2", "3"], quality.Values);
            var bloom = document.Options.Single(option => option.Name == "BLOOM");
            Assert.Equal(("false", "Glow around bright light", true), (bloom.Default, bloom.Comment, bloom.Toggle));
            Assert.Equal(["<profile>", "<empty>", "[LIGHT]", "QUALITY"], document.Screens.Single(screen => screen.Id == "").Items);
            Assert.Equal(["SHADOW", "shadowMapResolution", "BLOOM"], document.Screens.Single(screen => screen.Id == "LIGHT").Items);
            Assert.Equal("Licht", document.Screens.Single(screen => screen.Id == "LIGHT").Label);
            var high = document.Profiles.Single(profile => profile.Id == "HIGH");
            Assert.Equal(new Dictionary<string, string> { ["SHADOW"] = "true", ["QUALITY"] = "3", ["shadowMapResolution"] = "1024" }, high.Values);
            Assert.Equal("Sparsam", document.Profiles.Single(profile => profile.Id == "LOW").Label);
            Assert.Equal("none", document.Version);
        }

        [Fact]
        public async Task SavesOnlyChangedValues()
        {
            var (id, folder) = await instance();
            var document = await _shaders.Read(id, "Test Pack.zip");

            var saved = await _shaders.Save(id, "Test Pack.zip", new Dictionary<string, string> { ["QUALITY"] = "3", ["SHADOW"] = "true", ["BLOOM"] = "true" }, document.Version);

            Assert.Equal("BLOOM=true\nQUALITY=3\n", await File.ReadAllTextAsync(Path.Combine(folder, "Test Pack.zip.txt")));
            Assert.Equal(new Dictionary<string, string> { ["BLOOM"] = "true", ["QUALITY"] = "3" }, saved.Values);

            var reset = await _shaders.Save(id, "Test Pack.zip", new Dictionary<string, string>(), saved.Version);

            Assert.False(File.Exists(Path.Combine(folder, "Test Pack.zip.txt")));
            Assert.Empty(reset.Values);
        }

        [Fact]
        public async Task RejectsOutdatedVersionAndForeignFiles()
        {
            var (id, folder) = await instance();
            var document = await _shaders.Read(id, "Test Pack.zip");
            await File.WriteAllTextAsync(Path.Combine(folder, "Test Pack.zip.txt"), "QUALITY=1\n");

            var changed = await Assert.ThrowsAsync<AxoException>(() => _shaders.Save(id, "Test Pack.zip", new Dictionary<string, string>(), document.Version));

            Assert.Equal("shaderOptions.errors.changed", changed.Text.Code);
            await Assert.ThrowsAsync<AxoException>(() => _shaders.Read(id, "../mods/x.zip"));
            await Assert.ThrowsAsync<AxoException>(() => _shaders.Read(id, "missing.zip"));
        }
    }
}
