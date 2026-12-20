using System.Diagnostics;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Servers;
using AxoClient.Servers.Contract;

namespace AxoClient.Tests
{
    public class ServerLeftoversTests : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory("axo-leftover-").FullName;
        private readonly ServerLeftovers _leftovers = new();

        // cmd.exe unter dem Namen java.exe, das eine JAR offen hält und ohne Strg+C eine Minute weiterläuft.
        private async Task<RunningProcess> server(string? directory = null)
        {
            var java = Path.Combine(_directory, "java.exe");
            var jar = Path.Combine(directory ?? _directory, "paper-1.21.4.jar");
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), java);
            File.WriteAllText(jar, "jar");
            return await new ProcessRunner(await new TestServices().Get<ILogRedactor>()).Start("server:test",
                new ProcessStartInfo(java, $"/c \"ping -n 60 127.0.0.1 > nul < \"{jar}\"\""));
        }

        [Fact]
        public async Task FindsAndInterruptsProcessOfTheServer()
        {
            var process = await server();
            try
            {
                IReadOnlyList<int> found = [];
                for (var attempt = 0; attempt < 50 && !found.Contains(process.Pid); attempt++)
                {
                    await Task.Delay(100);
                    found = await _leftovers.Find(_directory);
                }
                Assert.Contains(process.Pid, found);

                var watch = Stopwatch.StartNew();
                await _leftovers.Stop(found, TimeSpan.FromSeconds(20));

                await process.Exited.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), "Strg+C kam nicht an, der Prozess wurde erst nach der Frist beendet.");
                Assert.Empty(await _leftovers.Find(_directory));
            }
            finally
            {
                await process.Stop();
            }
        }

        // Der Server gehört hier einem anderen ProcessRunner, so wie nach einem Absturz von AxoClient.
        [Fact]
        public async Task ManagerShowsAndStopsServerOfEarlierSession()
        {
            var services = new TestServices();
            var manager = await services.Get<ILocalServerManager>();
            var created = await manager.Create(new ServerRequest("Bauwelt", ServerSoftware.Paper, "1.21.4", 25570, 12, 2048, false, true));
            var process = await server(services.Paths.Server(created.Id));
            try
            {
                for (var attempt = 0; attempt < 50 && !await manager.IsRunning(created.Id); attempt++)
                {
                    await Task.Delay(100);
                }

                var view = Assert.Single(await manager.List());
                Assert.True(view.Running && view.Detached && !view.Stopping);
                Assert.Equal("servers.detached", (await Assert.ThrowsAsync<AxoException>(() => manager.SendCommand(created.Id, "list"))).Text.Code);

                await manager.Stop(created.Id);

                await process.Exited.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.False(Assert.Single(await manager.List()).Running);
            }
            finally
            {
                await process.Stop();
                Directory.Delete(services.Paths.Root, recursive: true);
            }
        }

        [Fact]
        public async Task SeesLockedWorld()
        {
            var world = Directory.CreateDirectory(Path.Combine(_directory, "world")).FullName;
            var file = Path.Combine(world, "session.lock");
            await File.WriteAllTextAsync(file, "\u2603");
            Assert.False(await _leftovers.IsWorldLocked(_directory));

            await using var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            stream.Lock(0, long.MaxValue);
            Assert.True(await _leftovers.IsWorldLocked(_directory));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_directory, true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
