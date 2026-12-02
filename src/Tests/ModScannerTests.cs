using System.IO.Compression;
using System.Text;
using AxoClient.Common;
using AxoClient.Content;

namespace AxoClient.Tests
{
    /// <summary>Prüfung von Mod-Jars: typische Stealer-Merkmale werden gefunden, gewöhnliche Mods bleiben unauffällig.</summary>
    public class ModScannerTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "axo-scan-" + Guid.NewGuid().ToString("N"));
        private readonly ModScanner _scanner;

        public ModScannerTests()
        {
            Directory.CreateDirectory(_directory);
            _scanner = new ModScanner(new AppPaths(_directory), new JsonHelper(), new AppLog(new LogRedactor()));
        }

        public void Dispose() => Directory.Delete(_directory, true);

        /// <summary>Jar mit Einträgen; Inhalte wie in einer Klasse (ASCII im Konstantenpool).</summary>
        private string jar(params (string Name, byte[] Data)[] entries)
        {
            var path = Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".jar");
            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
            foreach (var (name, data) in entries)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(data);
            }
            return path;
        }

        private byte[] classWith(params string[] strings) =>
            [0xCA, 0xFE, 0xBA, 0xBE, .. strings.SelectMany(text => (byte[])[0x01, 0, (byte)text.Length, .. Encoding.UTF8.GetBytes(text)])];

        [Fact]
        public void GewoehnlicheModIstUnauffaellig()
        {
            var path = jar(("fabric.mod.json", Encoding.UTF8.GetBytes("{\"id\":\"example\"}")),
                ("com/example/Mod.class", classWith("net/minecraft/client/MinecraftClient", "https://modrinth.com/mod/example", "discord")));
            Assert.Empty(_scanner.ScanFile(path));
        }

        [Fact]
        public void TokenDiebMitWebhookUndLauncherKontenWirdErkannt()
        {
            var path = jar(("a/b/C.class", classWith("https://discord.com/api/webhooks/123/abc", "\\.lunarclient\\settings\\game\\accounts.json")));
            var codes = _scanner.ScanFile(path).Select(finding => finding.Code).ToList();
            Assert.Contains("webhook", codes);
            Assert.Contains("launcherAccounts", codes);
            Assert.All(_scanner.ScanFile(path), finding => Assert.True(finding.Severe));
        }

        [Fact]
        public void PfadeMitSchraegstrichStattBackslashZaehlenAuch()
        {
            var path = jar(("x.class", classWith("AppData/Roaming/Microsoft/Windows/Start Menu/Programs/Startup")));
            Assert.Contains(_scanner.ScanFile(path), finding => finding.Code == "autostart");
        }

        [Fact]
        public void EingebetteteJarsUndProgrammeWerdenGeprueft()
        {
            var inner = File.ReadAllBytes(jar(("evil/Payload.class", classWith("https://api.telegram.org/bot123:abc/sendDocument"))));
            var path = jar(("META-INF/jars/lib.jar", inner), ("tools/update.exe", [0x4D, 0x5A]));
            var findings = _scanner.ScanFile(path);
            Assert.Contains(findings, finding => finding.Code == "telegram" && finding.Where == "META-INF/jars/lib.jar!/evil/Payload.class");
            Assert.Contains(findings, finding => finding.Code == "executable" && !finding.Severe);
        }

        [Fact]
        public async Task ErgebnisseWerdenJeHashZwischengespeichert()
        {
            var path = jar(("x.class", classWith("https://discordapp.com/api/webhooks/1/2")));
            Assert.Single(await _scanner.Scan(path, "abc", CancellationToken.None));
            File.Delete(path);
            // Datei weg, Ergebnis kommt aus dem Zwischenspeicher
            Assert.Single(await _scanner.Scan(path, "abc", CancellationToken.None));
            Assert.True(File.Exists(Path.Combine(_directory, "cache", "modscan.json")));
        }

        [Fact]
        public void KaputteDateiIstKeinFund()
        {
            var path = Path.Combine(_directory, "broken.jar");
            File.WriteAllText(path, "kein zip");
            Assert.Empty(_scanner.ScanFile(path));
        }
    }
}
