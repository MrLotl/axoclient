using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Servers.Contract;

namespace AxoClient.Tests
{
    public class ServerPropertiesTests : TempInstanceTest
    {
        private ILocalServerManager _servers = null!;
        private IServerAdmin _admin = null!;

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _servers = await Services.Get<ILocalServerManager>();
            _admin = await Services.Get<IServerAdmin>();
        }

        private async Task<LocalServer> server(ServerSoftware software = ServerSoftware.Paper) =>
            await _servers.Create(new ServerRequest("Bauwelt", software, "1.21.4", 25570, 12, 2048, false, true));

        private string fileOf(LocalServer server) => Path.Combine(Paths.ServerData(server.Id), "server.properties");

        [Fact]
        public async Task ShowsDefaultsBeforeFirstStart()
        {
            var created = await server();

            var document = await _admin.ReadPropertiesFile(created.Id);

            Assert.Equal("properties", document.Format);
            Assert.Contains("server-port=25570", document.Text);
            Assert.Contains("max-players=12", document.Text);
            Assert.Contains("motd=Bauwelt", document.Text);
        }

        [Fact]
        public async Task SaveKeepsUnknownKeysAndTakesOverPort()
        {
            var created = await server();
            Directory.CreateDirectory(Paths.ServerData(created.Id));
            await File.WriteAllTextAsync(fileOf(created), "#Minecraft server properties\nrcon.port=25575\nserver-port=25570\nmax-players=12\n");
            var document = await _admin.ReadPropertiesFile(created.Id);

            var saved = await _admin.SavePropertiesFile(created.Id,
                document.Text.Replace("25570", "25580").Replace("max-players=12", "max-players=40") + "motd=Grüße\n", document.Version);

            Assert.Contains("#Minecraft server properties", saved.Text);
            Assert.Contains("rcon.port=25575", saved.Text);
            Assert.Contains("motd=Gr\\u00fc\\u00dfe", saved.Text);
            var updated = await _servers.Get(created.Id);
            Assert.Equal(25580, updated.Port);
            Assert.Equal(40, updated.MaxPlayers);

            var backup = Assert.Single(await _admin.PropertiesBackups(created.Id));
            var restored = await _admin.RestorePropertiesFile(created.Id, backup.Id);
            Assert.Equal(document.Text, restored.Text);
            Assert.Equal(25570, (await _servers.Get(created.Id)).Port);
        }

        [Theory]
        [InlineData("80", "servers.portInvalid")]
        [InlineData("abc", "servers.portInvalid")]
        public async Task RejectsBrokenPort(string port, string code)
        {
            var created = await server();
            var document = await _admin.ReadPropertiesFile(created.Id);

            var exception = await Assert.ThrowsAsync<AxoException>(() =>
                _admin.SavePropertiesFile(created.Id, document.Text.Replace("25570", port), document.Version));

            Assert.Equal(code, exception.Text.Code);
            Assert.Equal(document.Text, await File.ReadAllTextAsync(fileOf(created)));
        }

        [Fact]
        public async Task BackdropIsRemembered()
        {
            var created = await server();

            await _servers.SetBackdrop(created.Id, true, 9);

            var view = Assert.Single(await _servers.List());
            Assert.True(view.GradientOnly);
            Assert.Equal(3, view.PanoramaView);
            Assert.Null(view.BannerUrl);
        }
    }
}
