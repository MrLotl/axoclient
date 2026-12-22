using System.IO.Compression;
using System.Text;
using AxoClient.Common;
using AxoClient.Content;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Launch;
using AxoClient.Launch.Checks;

namespace AxoClient.Tests
{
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

        private Task<string> jar(params (string Name, byte[] Data)[] entries)
        {
            var path = Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".jar");
            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
            foreach (var (name, data) in entries)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(data);
            }
            return Task.FromResult(path);
        }

        private Task<byte[]> classWith(params string[] strings) =>
            Task.FromResult<byte[]>([0xCA, 0xFE, 0xBA, 0xBE, .. strings.SelectMany(text => (byte[])[0x01, 0, (byte)text.Length, .. Encoding.UTF8.GetBytes(text)])]);

        [Fact]
        public async Task GewoehnlicheModIstUnauffaellig()
        {
            var path = await jar(("fabric.mod.json", Encoding.UTF8.GetBytes("{\"id\":\"example\"}")),
                ("com/example/Mod.class", await classWith("net/minecraft/client/MinecraftClient", "https://modrinth.com/mod/example", "discord")));
            Assert.Empty(await _scanner.ScanFile(path));
        }

        [Fact]
        public async Task TokenDiebMitWebhookUndLauncherKontenWirdErkannt()
        {
            var path = await jar(("a/b/C.class", await classWith("https://discord.com/api/webhooks/123/abc", "\\.lunarclient\\settings\\game\\accounts.json")));
            var codes = (await _scanner.ScanFile(path)).Select(finding => finding.Code).ToList();
            Assert.Contains("webhook", codes);
            Assert.Contains("launcherAccounts", codes);
            Assert.All(await _scanner.ScanFile(path), finding => Assert.True(finding.Severe));
        }

        [Fact]
        public async Task PfadeMitSchraegstrichStattBackslashZaehlenAuch()
        {
            var path = await jar(("x.class", await classWith("AppData/Roaming/Microsoft/Windows/Start Menu/Programs/Startup")));
            Assert.Contains(await _scanner.ScanFile(path), finding => finding.Code == "autostart");
        }

        [Fact]
        public async Task EingebetteteJarsUndProgrammeWerdenGeprueft()
        {
            var inner = File.ReadAllBytes(await jar(("evil/Payload.class", await classWith("https://api.telegram.org/bot123:abc/sendDocument"))));
            var path = await jar(("META-INF/jars/lib.jar", inner), ("tools/update.exe", [0x4D, 0x5A]));
            var findings = await _scanner.ScanFile(path);
            Assert.Contains(findings, finding => finding.Code == "telegram" && finding.Where == "META-INF/jars/lib.jar!/evil/Payload.class");
            Assert.Contains(findings, finding => finding.Code == "executable" && !finding.Severe);
        }

        [Fact]
        public async Task ErgebnisseWerdenJeHashZwischengespeichert()
        {
            var path = await jar(("x.class", await classWith("https://discordapp.com/api/webhooks/1/2")));
            Assert.Single(await _scanner.Scan(path, "abc", CancellationToken.None));
            File.Delete(path);
            Assert.Single(await _scanner.Scan(path, "abc", CancellationToken.None));
            Assert.True(File.Exists(Path.Combine(_directory, "cache", "modscan.json")));
        }

        [Fact]
        public async Task KaputteDateiGiltNichtAlsGeprueft()
        {
            var path = Path.Combine(_directory, "broken.jar");
            File.WriteAllText(path, "kein zip");
            await Assert.ThrowsAsync<InvalidDataException>(() => _scanner.Scan(path, "kaputt", CancellationToken.None));
            await Assert.ThrowsAsync<InvalidDataException>(() => _scanner.Scan(path, "kaputt", CancellationToken.None));
        }

        [Theory]
        [InlineData(ContentSource.Local, 8, true)]
        [InlineData(ContentSource.Modrinth, 8, true)]
        [InlineData(ContentSource.Modrinth, 500, false)]
        public async Task KaputteModWarntNurWennSieNichtNeuGeladenWird(ContentSource source, long expectedSize, bool warns)
        {
            var folders = await new TestServices().Get<IContentFolders>();
            var directory = Path.Combine(_directory, await folders.Of(ContentType.Mod));
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "broken.jar"), "kein zip");
            var content = new ContentDocument();
            content.Mods.Add(new ContentEntry
            {
                File = "broken.jar", Name = "Kaputt", Source = source, VersionId = "v1", Size = expectedSize, Hashes = new("abc", null)
            });
            var context = new LaunchContext
            {
                LaunchId = "test", Instance = null!, Content = content, Settings = null!, GamePath = null!, GameDir = _directory
            };

            var results = await new MalwareCheck(_scanner, null!, folders, new AppLog(new LogRedactor())).Run(context, CancellationToken.None);

            Assert.Equal(warns, results.Any(result => result.Severity == Severity.Warning && result.Message.Code == "pipeline.malware.damaged"));
        }
    }
}
