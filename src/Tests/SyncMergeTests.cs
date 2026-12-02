using AxoClient.DataModel.Settings;
using AxoClient.Instances;

namespace AxoClient.Tests
{
    /// <summary>Geteilte Einstellungen: welche Schlüssel wandern, und wie Änderungen aus dem Spiel ins Profil kommen.</summary>
    public class SyncMergeTests
    {
        private readonly SyncMerge _merge = new();
        private readonly SyncSettings _all = new() { Enabled = true, ResourcePacks = true };

        private Dictionary<string, string> options(string text) =>
            _merge.ParseOptions(text).ToDictionary(entry => entry.Key, entry => entry.Value);

        [Theory]
        [InlineData("key_key.jump", "keybinds")]
        [InlineData("soundCategory_master", "sound")]
        [InlineData("renderDistance", "video")]
        [InlineData("mouseSensitivity", "controls")]
        [InlineData("lang", "interface")]
        [InlineData("resourcePacks", "resourcepacks")]
        [InlineData("version", null)]
        [InlineData("lastServer", null)]
        public void BereicheDerSchluessel(string key, string? category) => Assert.Equal(category, _merge.CategoryOf(key));

        [Fact]
        public void VorhandeneZeilenBleibenAnIhremPlatzFehlendeKommenDazu()
        {
            var profile = new Dictionary<string, string> { ["key_key.jump"] = "key.keyboard.space", ["fov"] = "0.5", ["lastServer"] = "x" };
            var result = _merge.ApplyOptions("version:3955\nfov:0.0\nlastServer:old\n", profile, "4000", _all);
            Assert.Equal("version:3955\nfov:0.5\nlastServer:old\nkey_key.jump:key.keyboard.space\n", result);
        }

        [Fact]
        public void NeueDateiBekommtDieDatenversionDesProfils()
        {
            var profile = new Dictionary<string, string> { ["fov"] = "0.5" };
            Assert.Equal("version:4000\nfov:0.5\n", _merge.ApplyOptions(null, profile, "4000", _all));
        }

        [Fact]
        public void AbgeschalteteBereicheBleibenUnberuehrt()
        {
            var onlyKeys = new SyncSettings { Enabled = true, Video = false };
            var result = _merge.ApplyOptions("fov:0.0\n", new Dictionary<string, string> { ["fov"] = "0.5", ["key_key.jump"] = "key.keyboard.j" }, null, onlyKeys);
            Assert.Equal("fov:0.0\nkey_key.jump:key.keyboard.j\n", result);
        }

        [Fact]
        public void NurImSpielGeaenderteWerteWandernZurueck()
        {
            var profile = new Dictionary<string, string> { ["fov"] = "0.5", ["gamma"] = "1.0" };
            var atStart = options("fov:0.5\ngamma:1.0\n");
            // Inzwischen hat eine andere Instanz gamma auf 0.2 gesetzt; hier wurde nur fov geändert
            profile["gamma"] = "0.2";
            var changed = _merge.CaptureOptions(options("fov:0.9\ngamma:1.0\nkey_key.mod:key.keyboard.k\n"), atStart, profile, _all);
            Assert.True(changed);
            Assert.Equal("0.9", profile["fov"]);
            Assert.Equal("0.2", profile["gamma"]);
            Assert.Equal("key.keyboard.k", profile["key_key.mod"]);
        }

        [Fact]
        public void ServerlisteHinzufuegenLoeschenUmbenennen()
        {
            List<(string, string)> profile = [("Hypixel", "mc.hypixel.net"), ("Freund", "freund.de"), ("Alt", "alt.de")];
            List<(string, string)> atStart = [.. profile, ("Modpack", "pack.de")];
            List<(string, string)> now = [("Hypixel", "mc.hypixel.net"), ("Bester Freund", "freund.de"), ("Modpack", "pack.de"), ("Neu", "neu.de")];
            var merged = _merge.CaptureServers(profile, atStart, now);
            Assert.Equal([("Hypixel", "mc.hypixel.net"), ("Bester Freund", "freund.de"), ("Neu", "neu.de")], merged);
        }

        [Fact]
        public void BeimStartErstDasProfilDannEigeneServer()
        {
            var applied = _merge.ApplyServers([("A", "a.de")], [("Eigener", "own.de"), ("A anders", "A.DE")]);
            Assert.Equal([("A", "a.de"), ("Eigener", "own.de")], applied);
        }
    }
}
