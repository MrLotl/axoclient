using System.Net;
using System.Security.Cryptography;
using System.Text;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Servers;
using AxoClient.Servers.Contract;

namespace AxoClient.Tests
{
    public sealed class ServerAddonTests : IDisposable
    {
        private static readonly byte[] _oldJar = Encoding.ASCII.GetBytes("alte Fassung");
        private static readonly byte[] _newJar = Encoding.ASCII.GetBytes("neue Fassung");
        private readonly TestServices _services = new(http: new ModrinthStub());

        public void Dispose()
        {
            if (Directory.Exists(_services.Paths.Root))
            {
                Directory.Delete(_services.Paths.Root, recursive: true);
            }
        }

        private async Task<(IServerAdmin Admin, string Id, string Data)> paper()
        {
            var created = await (await _services.Get<ILocalServerManager>()).Create(new ServerRequest("Bauwelt", ServerSoftware.Paper, "1.21.4", 25570, 12, 2048, false, true));
            var data = _services.Paths.ServerData(created.Id);
            Directory.CreateDirectory(Path.Combine(data, "plugins"));
            return (await _services.Get<IServerAdmin>(), created.Id, data);
        }

        private async Task update(IServerAdmin admin, string id)
        {
            var updates = await admin.AddonUpdates(id);
            await (await _services.Get<IJobManager>()).Run("test", new TextRef("test"), job => admin.UpdateAddons(id, updates, job));
        }

        [Fact]
        public async Task FindsUpdateForManuallyAddedPlugin()
        {
            var (admin, id, data) = await paper();
            await File.WriteAllBytesAsync(Path.Combine(data, "plugins", "irgendwas.jar"), _oldJar);
            await File.WriteAllTextAsync(Path.Combine(data, "plugins", "eigenes.jar"), "unbekannt");

            var update = Assert.Single(await admin.AddonUpdates(id));

            Assert.Equal(("irgendwas.jar", "Testplugin", "1.0", "2.0"), (update.File, update.Name, update.OldVersion, update.NewVersion));
            // Auch die Liste kennt das Plugin danach mit Namen und Version.
            var addon = (await admin.Addons(id)).Single(entry => entry.File == "irgendwas.jar");
            Assert.Equal(("Testplugin", "1.0"), (addon.Name, addon.Version));
        }

        [Fact]
        public async Task UpdateReplacesOldFile()
        {
            var (admin, id, data) = await paper();
            await File.WriteAllBytesAsync(Path.Combine(data, "plugins", "irgendwas.jar"), _oldJar);

            await update(admin, id);

            Assert.Equal(["testplugin-2.0.jar"], Directory.GetFiles(Path.Combine(data, "plugins")).Select(Path.GetFileName));
            Assert.Empty(await admin.AddonUpdates(id));
        }

        [Fact]
        public async Task UpdateKeepsPluginDisabled()
        {
            var (admin, id, data) = await paper();
            await File.WriteAllBytesAsync(Path.Combine(data, "plugins", "irgendwas.jar.disabled"), _oldJar);

            await update(admin, id);

            Assert.Equal(["testplugin-2.0.jar.disabled"], Directory.GetFiles(Path.Combine(data, "plugins")).Select(Path.GetFileName));
            Assert.Equal("2.0", (await admin.Addons(id)).Single().Version);
        }

        [Fact]
        public async Task ListsPluginSettingsWithTheirPlugin()
        {
            var (_, id, data) = await paper();
            await File.WriteAllTextAsync(Path.Combine(data, "plugins", "LuckPerms-Bukkit-5.4.jar"), "x");
            Directory.CreateDirectory(Path.Combine(data, "plugins", "LuckPerms"));
            Directory.CreateDirectory(Path.Combine(data, "plugins", "Essentials", "userdata"));
            await File.WriteAllTextAsync(Path.Combine(data, "plugins", "LuckPerms", "config.yml"), "server: global\n");
            await File.WriteAllTextAsync(Path.Combine(data, "plugins", "Essentials", "config.yml"), "a: 1\n");
            await File.WriteAllTextAsync(Path.Combine(data, "plugins", "Essentials", "userdata", "spieler.yml"), "geld: 1\n");
            await File.WriteAllTextAsync(Path.Combine(data, "spigot.yml"), "settings:\n  debug: false\n");
            await File.WriteAllTextAsync(Path.Combine(data, "server.properties"), "motd=x\n");
            var configs = await _services.Get<IServerConfigManager>();

            var files = await configs.List(id, CancellationToken.None);

            Assert.Equal(
                [("plugins/LuckPerms/config.yml", "LuckPerms-Bukkit-5.4"), ("spigot.yml", "Paper"), ("plugins/Essentials/config.yml", null)],
                files.Select(file => (file.Path, file.ModName)));
            Assert.All(files, file => Assert.Equal("yaml", file.Format));
        }

        [Fact]
        public async Task SavesPluginSettingsWithBackup()
        {
            var (_, id, data) = await paper();
            await File.WriteAllTextAsync(Path.Combine(data, "spigot.yml"), "a: 1\n");
            var configs = await _services.Get<IServerConfigManager>();
            var document = await configs.Read(id, "spigot.yml");

            await configs.Save(id, "spigot.yml", "a: 2\n", document.Version);

            Assert.Equal("a: 2\n", await File.ReadAllTextAsync(Path.Combine(data, "spigot.yml")));
            Assert.Single(await configs.Backups(id, "spigot.yml"));
        }

        [Theory]
        [InlineData("server.properties")]
        [InlineData("ops.json")]
        [InlineData("plugins/../ops.json")]
        [InlineData("../server.json")]
        [InlineData("C:/Windows/win.ini")]
        public async Task RejectsOtherServerFiles(string path)
        {
            var (_, id, _) = await paper();
            var configs = await _services.Get<IServerConfigManager>();

            await Assert.ThrowsAsync<AxoException>(() => configs.Read(id, path));
        }

        [Fact]
        public void ReadsTpsFromPaperAndHidesOnlyItsOwnAnswer()
        {
            const string answer = "[12:00:00 INFO]: TPS from last 1m, 5m, 15m: *20.0, 19.5, 18.0";
            var probe = new TpsProbe(ServerSoftware.Paper);

            Assert.False(probe.Answers(answer));
            Assert.Equal("tps", probe.Ask());
            Assert.False(probe.Answers("[12:00:00 INFO]: Alex joined the game"));
            Assert.True(probe.Answers(answer));
            Assert.False(probe.Answers(answer));
            Assert.Equal(20.0, probe.Tps);
        }

        [Fact]
        public void CalculatesTpsFromGameTime()
        {
            var now = DateTimeOffset.UnixEpoch;
            var probe = new TpsProbe(ServerSoftware.Fabric, () => now);
            probe.Ask();
            Assert.True(probe.Answers("[12:00:00] [Server thread/INFO]: The time is 1000"));
            Assert.Null(probe.Tps);
            now = now.AddSeconds(30);
            probe.Ask();

            Assert.True(probe.Answers("[12:00:30] [Server thread/INFO]: The time is 1450"));

            Assert.Equal(15.0, probe.Tps);
        }

        [Fact]
        public void StopsAskingWithoutAnswer()
        {
            var probe = new TpsProbe(ServerSoftware.Vanilla);

            Assert.Equal(3, Enumerable.Range(0, 10).Count(_ => probe.Ask() != null));
            Assert.Null(new TpsProbe(ServerSoftware.Velocity).Ask());
        }

        [Fact]
        public void CollectsReportedLag()
        {
            var probe = new TpsProbe(ServerSoftware.Paper);
            probe.Notice("[12:00:00 WARN]: Can't keep up! Is the server overloaded? Running 2345ms or 46 ticks behind");

            Assert.Equal(2345, probe.TakeLag());
            Assert.Null(probe.TakeLag());
        }

        // Steht für Modrinth: kennt ein Plugin mit einer alten und einer neuen Fassung.
        private sealed class ModrinthStub : HttpMessageHandler
        {
            private static readonly string _oldHash = Convert.ToHexStringLower(SHA1.HashData(_oldJar));
            private static readonly string _newHash = Convert.ToHexStringLower(SHA1.HashData(_newJar));

            private static string version(bool latest) => $$"""
                {"id":"{{(latest ? "version2" : "version1")}}","project_id":"AbCdEf12","version_number":"{{(latest ? "2.0" : "1.0")}}","version_type":"release",
                 "date_published":"{{(latest ? "2026-02-01" : "2026-01-01")}}T00:00:00Z","dependencies":[],
                 "files":[{"url":"https://cdn.modrinth.com/data/x.jar","filename":"testplugin-{{(latest ? "2.0" : "1.0")}}.jar","primary":true,
                 "size":{{(latest ? _newJar : _oldJar).Length}},"hashes":{"sha1":"{{(latest ? _newHash : _oldHash)}}"} }]}
                """;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var asked = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
                string known(Func<bool, bool> latest) => "{" + string.Join(",", new[] { (Hash: _oldHash, New: false), (Hash: _newHash, New: true) }
                    .Where(entry => asked.Contains(entry.Hash)).Select(entry => $"\"{entry.Hash}\":{version(latest(entry.New))}")) + "}";
                var path = request.RequestUri!.AbsolutePath;
                var content = path.EndsWith("x.jar") ? new ByteArrayContent(_newJar) : new StringContent(
                    path.EndsWith("/version_files") ? known(isNew => isNew)
                    : path.EndsWith("/version_files/update") ? known(_ => true)
                    : path.EndsWith("/projects") ? """[{"id":"AbCdEf12","title":"Testplugin","icon_url":null}]"""
                    : path.EndsWith("/project/AbCdEf12") ? """{"id":"AbCdEf12","title":"Testplugin","icon_url":null}"""
                    : path.EndsWith("/version") ? $"[{version(true)},{version(false)}]"
                    : throw new InvalidOperationException(path), Encoding.UTF8, "application/json");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content, RequestMessage = request };
            }
        }
    }
}
