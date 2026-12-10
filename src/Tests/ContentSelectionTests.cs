using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Instances;

namespace AxoClient.Tests
{
    public class ContentSelectionTests : TempInstanceTest
    {
        [Fact]
        public async Task SetEnabledManySwitchesOnlyTheChosenFiles()
        {
            var instance = await Instances.Create(new CreateInstanceRequest("Test", "1.21.1", LoaderType.Fabric, "0.16.0"));
            var mods = await Content.Folder(instance.Id, ContentType.Mod);
            await WriteZip(Path.Combine(mods, "sodium.jar"), "sodium");
            await WriteZip(Path.Combine(mods, "lithium.jar"), "lithium");
            await WriteZip(Path.Combine(mods, "iris.jar"), "iris");
            await Content.Sync(instance.Id);

            await Content.SetEnabledMany(instance.Id, ContentType.Mod, ["sodium.jar", "lithium.jar"], false);

            Assert.True(File.Exists(Path.Combine(mods, "sodium.jar.disabled")));
            Assert.True(File.Exists(Path.Combine(mods, "lithium.jar.disabled")));
            Assert.True(File.Exists(Path.Combine(mods, "iris.jar")));
            var disabled = await Content.List(instance.Id, ContentType.Mod);
            Assert.False(disabled.Single(item => item.File == "sodium.jar").Enabled);
            Assert.False(disabled.Single(item => item.File == "lithium.jar").Enabled);
            Assert.True(disabled.Single(item => item.File == "iris.jar").Enabled);

            await Content.SetEnabledMany(instance.Id, ContentType.Mod, ["sodium.jar", "lithium.jar"], true);

            Assert.True(File.Exists(Path.Combine(mods, "sodium.jar")));
            Assert.True(File.Exists(Path.Combine(mods, "lithium.jar")));
            var enabled = await Content.List(instance.Id, ContentType.Mod);
            Assert.All(enabled.Where(item => item.File != "iris.jar" && !item.Locked), item => Assert.True(item.Enabled));
        }
    }
}
