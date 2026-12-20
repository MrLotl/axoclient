using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Instances.Contract;
using AxoClient.Remote.Hosts;
using AxoClient.Remote.Security;
using AxoClient.Remote.Tunnels;
using AxoClient.Servers.Contract;
using Xunit.Abstractions;

namespace AxoClient.Tests
{
    public class TunnelPaceTests
    {
        [Fact]
        public void Large_amounts_are_slowed_down_and_small_ones_are_not()
        {
            var pace = new TunnelPace();
            Assert.Equal(TimeSpan.Zero, pace.Next(1000));
            for (var i = 0; i < 100; i++)
            {
                pace.Next(16 * 1024);
            }

            // 1,6 MB bei 8 MB/s sind rund 200 ms, ein wenig Vorsprung ist erlaubt.
            Assert.InRange(pace.Next(1).TotalMilliseconds, 100, 210);
        }
    }

    // Beim Beenden schließt AxoClient alle Tunnel im Programm. Diese Tests dürfen deshalb nicht gleichzeitig laufen.
    [Collection("Tunnel")]
    public class TunnelTests(ITestOutputHelper output)
    {
        [Fact]
        public void Address_survives_text_and_rejects_everything_else()
        {
            var address = new TunnelAddress(TunnelAddress.RoomOf(RoomKey.Create()), TunnelAddress.NewSecret());
            var text = address.ToString();
            Assert.Matches("^[a-z2-7]{52}\\.link\\.axoclient\\.app$", text);
            foreach (var form in new[] { text, $" {text.ToUpperInvariant()} ", text + ":25565" })
            {
                var parsed = TunnelAddress.Parse(form)!;
                Assert.Equal(address.Room, parsed.Room);
                Assert.Equal(address.Secret, parsed.Secret);
            }

            foreach (var other in new[] { null, "", "play.example.org", "link.axoclient.app", text[1..], "1" + text[1..], text + ".evil.com" })
            {
                Assert.Null(TunnelAddress.Parse(other));
            }
        }

        [Fact]
        public async Task Friends_reach_the_server_through_axoclient()
        {
            await using var setup = await Setup.Create();
            var view = await setup.Hosts.Set("a", true, CancellationToken.None);
            Assert.True(view.Supported);
            var address = view.Address!;
            await until(async () => (await setup.Hosts.View("a")).Online);

            var watch = Stopwatch.StartNew();
            var local = await setup.Proxy.Open(address);
            output.WriteLine($"Verbindung steht nach {watch.ElapsedMilliseconds} ms");
            Assert.StartsWith("127.0.0.1:", local);
            Assert.Equal(local, await setup.Proxy.Open(address));
            Assert.Equal(address, setup.Proxy.Original(local));
            Assert.Equal("play.example.org", await setup.Proxy.Open("play.example.org"));
            Assert.Equal("play.example.org", setup.Proxy.Original("play.example.org"));
            Assert.DoesNotContain(address, InviteAddress.Label(address));
            Assert.Equal("play.example.org", InviteAddress.Label("play.example.org"));
            Assert.Equal(1, (await setup.Hosts.View("a")).Friends);

            // Mehrere Verbindungen gleichzeitig, jede bekommt genau ihre Daten zurück
            await Task.WhenAll(Enumerable.Range(0, 4).Select(async index =>
            {
                using var client = await connect(local);
                var data = RandomNumberGenerator.GetBytes(3_000_000 + index);
                var sending = client.GetStream().WriteAsync(data).AsTask();
                var received = new byte[data.Length];
                await client.GetStream().ReadExactlyAsync(received).AsTask().WaitAsync(TimeSpan.FromSeconds(60));
                await sending;
                Assert.Equal(data, received);
            }));

            using (var client = await connect(local))
            {
                var stream = client.GetStream();
                var one = new byte[1];
                watch.Restart();
                for (var i = 0; i < 200; i++)
                {
                    await stream.WriteAsync(one);
                    await stream.ReadExactlyAsync(one);
                }

                output.WriteLine($"Hin und zurück: {watch.Elapsed.TotalMilliseconds / 200:0.00} ms");

                const int size = 40_000_000;
                watch.Restart();
                var sending = Task.Run(async () =>
                {
                    var chunk = new byte[1_000_000];
                    for (var i = 0; i < size / chunk.Length; i++)
                    {
                        await stream.WriteAsync(chunk);
                    }
                });
                await stream.ReadExactlyAsync(new byte[size]).AsTask().WaitAsync(TimeSpan.FromSeconds(60));
                await sending;
                output.WriteLine($"Durchsatz hin und zurück: {size / 1e6 / watch.Elapsed.TotalSeconds:0} MB/s");

                // Legt eine Seite auf, merkt es die andere
                client.Client.Shutdown(SocketShutdown.Send);
                Assert.Equal(0, await stream.ReadAsync(one).AsTask().WaitAsync(TimeSpan.FromSeconds(10)));
            }
        }

        [Fact]
        public async Task Sharing_ends_with_the_switch_and_with_the_server()
        {
            await using var setup = await Setup.Create();
            var address = (await setup.Hosts.Set("a", true, CancellationToken.None)).Address!;
            await until(async () => (await setup.Hosts.View("a")).Online);

            // Wer das Geheimnis nicht kennt, kommt nicht hinein
            var wrong = TunnelAddress.Parse(address)! with { Secret = new byte[16] };
            Assert.Equal("tunnel.offline", (await Assert.ThrowsAsync<AxoException>(() => setup.Proxy.Open(wrong.ToString()))).Code);

            var local = await setup.Proxy.Open(address);
            using var client = await connect(local);
            await client.GetStream().WriteAsync(new byte[10]);
            await client.GetStream().ReadExactlyAsync(new byte[10]);

            setup.Running = false;
            setup.Events.Publish("servers.changed");
            Assert.Equal(0, await client.GetStream().ReadAsync(new byte[1]).AsTask().WaitAsync(TimeSpan.FromSeconds(20)));
            await until(async () => !(await setup.Hosts.View("a")).Online);

            // Nach einem Neustart gilt dieselbe Adresse, und Minecraft darf am selben Port neu verbinden
            setup.Running = true;
            setup.Events.Publish("servers.changed");
            await until(async () => (await setup.Hosts.View("a")).Online);
            Assert.Equal(address, (await setup.Hosts.View("a")).Address);
            using (var again = await connect(local))
            {
                await again.GetStream().WriteAsync(new byte[10]);
                await again.GetStream().ReadExactlyAsync(new byte[10]).AsTask().WaitAsync(TimeSpan.FromSeconds(30));
            }

            // Aus und wieder an: alte Einladungen gelten nicht mehr
            Assert.Null((await setup.Hosts.Set("a", false, CancellationToken.None)).Address);
            Assert.NotEqual(address, (await setup.Hosts.Set("a", true, CancellationToken.None)).Address);
        }

        [Fact]
        public async Task Everyone_joins_by_name_until_it_is_invitation_only_again()
        {
            await using var setup = await Setup.Create();
            var view = await setup.Hosts.SetPublic("a", true, CancellationToken.None);
            Assert.NotNull(view.Address);
            Assert.NotEqual(view.Address, view.PublicAddress);
            setup.Named = view.PublicAddress;
            await until(async () => (await setup.Hosts.View("a")).Online);

            const string name = "lukas.play.axoclient.app";
            Assert.Equal("other.play.axoclient.app", await setup.Proxy.Open("other.play.axoclient.app"));
            string? local = null;
            await until(async () =>
            {
                try
                {
                    local = await setup.Proxy.Open(name);
                    return true;
                }
                catch (AxoException exception) when (exception.Code == "tunnel.offline")
                {
                    // Der zweite Raum ist vielleicht einen Moment später bereit.
                    return false;
                }
            });
            Assert.StartsWith("127.0.0.1:", local);
            Assert.Equal(name, setup.Proxy.Original(local!));
            var invited = await setup.Proxy.Open(view.Address!);
            Assert.NotEqual(local, invited);
            Assert.Equal(2, (await setup.Hosts.View("a")).Friends);

            using var stranger = await connect(local!);
            using var friend = await connect(invited);
            foreach (var client in new[] { stranger, friend })
            {
                await client.GetStream().WriteAsync(new byte[10]);
                await client.GetStream().ReadExactlyAsync(new byte[10]).AsTask().WaitAsync(TimeSpan.FromSeconds(20));
            }

            // Nur mit Einladung: Fremde fliegen hinaus, Eingeladene spielen weiter
            view = await setup.Hosts.SetPublic("a", false, CancellationToken.None);
            Assert.Null(view.PublicAddress);
            Assert.NotNull(view.Address);
            Assert.Equal(0, await stranger.GetStream().ReadAsync(new byte[1]).AsTask().WaitAsync(TimeSpan.FromSeconds(20)));
            await friend.GetStream().WriteAsync(new byte[10]);
            await friend.GetStream().ReadExactlyAsync(new byte[10]).AsTask().WaitAsync(TimeSpan.FromSeconds(20));
        }

        [Theory]
        [InlineData("lukas.play.axoclient.app", "lukas")]
        [InlineData(" Lukas.PLAY.axoclient.app:25565", "lukas")]
        [InlineData("play.axoclient.app", null)]
        [InlineData("a.b.play.axoclient.app", null)]
        [InlineData("lukas.play.axoclient.app.evil.com", null)]
        [InlineData(null, null)]
        public void Names_are_recognized(string? address, string? expected) => Assert.Equal(expected, InviteAddress.NameOf(address));

        private static async Task<TcpClient> connect(string local)
        {
            var client = new TcpClient();
            await client.ConnectAsync(IPEndPoint.Parse(local));
            return client;
        }

        private static async Task until(Func<Task<bool>> condition)
        {
            var watch = Stopwatch.StartNew();
            while (!await condition())
            {
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "Zeit abgelaufen");
                await Task.Delay(20);
            }
        }

        private sealed class Setup : IRelayAccess, ITunnelNames, IAsyncDisposable
        {
            private readonly TestRelay _relay = new();
            private readonly TcpListener _server = new(IPAddress.Loopback, 0);

            public required TunnelHosts Hosts { get; init; }
            public required TunnelProxy Proxy { get; init; }
            public EventHub Events { get; } = new(new AppLog(new LogRedactor()));
            public bool Running { get; set; } = true;
            public string? Named { get; set; }
            public Task<string?> Resolve(string name, CancellationToken cancellationToken) => Task.FromResult(name == "lukas" ? Named : null);
            public string BaseUrl => _relay.Url;
            public int Port => ((IPEndPoint)_server.LocalEndpoint).Port;

            public Task<string?> Token(CancellationToken cancellationToken) => Task.FromResult<string?>(null);

            [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
            private Setup()
            {
                _server.Start();
                _ = echo();
                var paths = new AppPaths(Path.Combine(Path.GetTempPath(), "axo-tunnel-" + Guid.NewGuid().ToString("N")));
                Directory.CreateDirectory(paths.Root);
                var json = new JsonHelper();
                var appLog = new AppLog(new LogRedactor());
                var servers = DispatchProxy.Create<ILocalServerManager, Servers>();
                ((Servers)servers).Setup = this;
                Hosts = new TunnelHosts(paths, new TunnelRelay(BaseUrl), servers, Events, new JsonStoreFactory(json, appLog), json,
                    new ExceptionHelper(new LogRedactor()), appLog);
                Proxy = new TunnelProxy(this, json, appLog, this);
            }

            public static async Task<Setup> Create()
            {
                var setup = new Setup();
                await setup.Hosts.Start();
                return setup;
            }

            private async Task echo()
            {
                try
                {
                    while (true)
                    {
                        _ = serve(await _server.AcceptTcpClientAsync());
                    }
                }
                catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
                {
                }

                static async Task serve(TcpClient client)
                {
                    using (client)
                    {
                        try
                        {
                            await client.GetStream().CopyToAsync(client.GetStream());
                        }
                        catch (IOException)
                        {
                        }
                    }
                }
            }

            public async ValueTask DisposeAsync()
            {
                Proxy.Dispose();
                Hosts.Dispose();
                _server.Dispose();
                _relay.Dispose();
                await TunnelLibrary.Shutdown();
            }
        }

        public class Servers : DispatchProxy
        {
            internal object? Setup { get; set; }

            protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            {
                var setup = (Setup)Setup!;
                return targetMethod!.Name switch
                {
                    "Get" => Task.FromResult(new LocalServer()),
                    "List" => Task.FromResult<IReadOnlyList<ServerView>>([new ServerView("a", "Test", default, "1.21", setup.Port, 20, 2048, false, true, setup.Running, false,
                        false, 0, [], null, null, null, null, "", null, false, 0, null, 0)]),
                    _ => throw new NotSupportedException(targetMethod.Name)
                };
            }
        }
    }
}
