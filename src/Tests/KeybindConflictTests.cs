using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.Instances;

namespace AxoClient.Tests
{
    /// <summary>Tastenkonflikte aus options.txt erkennen und lösen.</summary>
    public class KeybindConflictTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "axo-keys-" + Guid.NewGuid().ToString("N"));
        private readonly KeybindConflicts _conflicts;

        public KeybindConflictTests()
        {
            _conflicts = new KeybindConflicts(new AppPaths(_root), new TextHelper());
        }

        public void Dispose()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        private const string Options = "version:4189\nkey_key.drop:key.keyboard.q\nkey_key.sodium.toggle:key.keyboard.r\n" +
                                       "key_key.jei.recipe:key.keyboard.r\nkey_key.hotbar.1:key.keyboard.1\nkey_key.xaero.map:key.keyboard.1\n" +
                                       "key_key.a:key.keyboard.unknown\nkey_key.b:key.keyboard.unknown\nkey_key.forge.x:key.keyboard.r:CONTROL\n";

        [Fact]
        public void GleicheTasteIstEinKonfliktOhneTasteUndMitZusatztasteNicht()
        {
            var conflicts = _conflicts.FindIn(Options);
            Assert.Equal(["key.keyboard.1", "key.keyboard.r"], conflicts.Select(conflict => conflict.Key));
            var one = conflicts[0].Bindings;
            Assert.Equal([("key.hotbar.1", "minecraft"), ("key.xaero.map", "xaero")], one.Select(binding => (binding.Action, binding.Owner)));
            Assert.Equal(["sodium", "jei"], conflicts[1].Bindings.Select(binding => binding.Owner));
        }

        [Fact]
        public async Task LoesenAendertNurDieGewaehltenZeilen()
        {
            var id = "test";
            var directory = Path.Combine(_root, "instances", id, "minecraft");
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(Path.Combine(directory, "options.txt"), Options);
            await _conflicts.Resolve(id, [new KeyChange("key_key.jei.recipe", "key.keyboard.u"), new KeyChange("key_key.xaero.map", "key.keyboard.unknown")],
                CancellationToken.None);
            Assert.Empty(_conflicts.Find(id));
            var text = await File.ReadAllTextAsync(Path.Combine(directory, "options.txt"));
            Assert.Contains("key_key.jei.recipe:key.keyboard.u\n", text);
            Assert.Contains("key_key.sodium.toggle:key.keyboard.r\n", text);
            await Assert.ThrowsAsync<AxoException>(() => _conflicts.Resolve(id, [new KeyChange("key_key.drop", "rm -rf")], CancellationToken.None));
        }
    }
}
