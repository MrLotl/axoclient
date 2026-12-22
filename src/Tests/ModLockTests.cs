using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;

namespace AxoClient.Tests
{
    public class ModLockTests
    {
        private Task<ContentEntry> mod(string file, string? project = null, ContentSource source = ContentSource.Modrinth) =>
            Task.FromResult<ContentEntry>(new() { File = file, Name = file, ProjectId = project, Source = source });

        [Fact]
        public async Task OffLocksNothing()
        {
            var modLock = new ModLock();
            Assert.False(modLock.IsLocked(await mod("sodium.jar", "AANobbMI")));
            Assert.True(modLock.CanAdd());
        }

        [Fact]
        public async Task PackLocksOnlyModsPresentWhenEnabled()
        {
            var modLock = new ModLock();
            modLock.SetLevel(ModLockLevel.Pack, [await mod("sodium.jar", "AANobbMI"), await mod("own.jar", source: ContentSource.Local)]);
            Assert.True(modLock.IsLocked(await mod("sodium-0.6.jar", "AANobbMI")));
            Assert.True(modLock.IsLocked(await mod("own.jar", source: ContentSource.Local)));
            Assert.False(modLock.IsLocked(await mod("added-later.jar", "P7dR8mSH")));
            Assert.True(modLock.CanAdd());
        }

        [Fact]
        public async Task FullLocksEverythingButTheLauncherMod()
        {
            var modLock = new ModLock();
            modLock.SetLevel(ModLockLevel.Full, []);
            Assert.True(modLock.IsLocked(await mod("anything.jar")));
            Assert.False(modLock.IsLocked(await mod("axoclient.jar", source: ContentSource.AxoClient)));
            Assert.False(modLock.CanAdd());
            Assert.Throws<AxoException>(modLock.ThrowIfCannotAdd);
        }

        [Fact]
        public async Task SwitchingBetweenLevelsKeepsPackList()
        {
            var modLock = new ModLock();
            modLock.SetLevel(ModLockLevel.Pack, [await mod("a.jar", "A")]);
            modLock.SetLevel(ModLockLevel.Full, [await mod("a.jar", "A"), await mod("b.jar", "B")]);
            modLock.SetLevel(ModLockLevel.Pack, [await mod("a.jar", "A"), await mod("b.jar", "B")]);
            Assert.Equal(["project:A"], modLock.PackMods);
        }

        [Fact]
        public async Task OffClearsPackList()
        {
            var modLock = new ModLock();
            modLock.SetLevel(ModLockLevel.Pack, [await mod("a.jar", "A")]);
            modLock.SetLevel(ModLockLevel.Off, []);
            Assert.Empty(modLock.PackMods);
        }
    }
}
