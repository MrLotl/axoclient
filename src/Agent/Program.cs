using System.Runtime.InteropServices;
using AxoClient.Common;
using AxoClient.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace AxoClient.Agent
{
    public static class Program
    {
        public static async Task<int> Main(string[] arguments)
        {
            var folders = AgentFolders.Default();
            try
            {
                folders.Create();
                switch (arguments)
                {
                    case []:
                        return await new AgentConsole(folders).Pair();
                    case ["--service"]:
                        return await runService(folders);
                    case ["--stop"]:
                        return await new AgentConsole(folders).Stop();
                    case ["--version"]:
                        await Console.Out.WriteLineAsync(new AppInfo().Version);
                        return 0;
                    default:
                        await Console.Out.WriteLineAsync("axoserver          zeigt einen Code, mit dem AxoClient diesen Rechner steuern darf");
                        await Console.Out.WriteLineAsync("axoserver --stop   beendet das Programm und alle seine Minecraft-Server");
                        return arguments is ["--help"] ? 0 : 1;
                }
            }
            catch (UnauthorizedAccessException exception)
            {
                await Console.Error.WriteLineAsync(exception.Message);
                return 1;
            }
        }

        private static async Task<int> runService(AgentFolders folders)
        {
            // Löst sich von der Konsole, sonst wäre mit ihrem Schließen alles vorbei.
            if (!OperatingSystem.IsWindows())
            {
                setsid();
            }

            FileStream single;
            try
            {
                single = new FileStream(Path.Combine(folders.Data, "service.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                return 0;
            }

            await using (single)
            {
                var appInfo = new AppInfo();
                var relayUrl = RelaySocket.OverrideUrl ?? appInfo.ServiceUrl + "/v2";
                await using var provider = AgentServices.Create(folders, relayUrl);
                var appLog = provider.GetRequiredService<IAppLog>();
                await appLog.Initialize(provider.GetRequiredService<AppPaths>().Logs);
                await appLog.Prune();
                try
                {
                    await provider.GetRequiredService<AgentState>().Load();
                    await appLog.Info($"axoserver {appInfo.Version} startet");
                    await ActivatorUtilities.CreateInstance<AgentService>(provider, folders, relayUrl).Run();
                    return 0;
                }
                catch (Exception exception)
                {
                    appLog.Error("Unerwartet beendet", exception);
                    await Task.Delay(500);
                    return 1;
                }
            }
        }

        [DllImport("libc")]
        private static extern int setsid();
    }
}
