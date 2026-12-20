using System.Diagnostics;
using System.Runtime.ExceptionServices;
using AxoClient.Common;
using AxoClient.Servers.Contract;
using Microsoft.Extensions.DependencyInjection;

namespace AxoClient.App
{
    internal class Program
    {
        [STAThread]
        private static int Main(string[] arguments)
        {
            var exitCode = 1;
            ExceptionDispatchInfo? failure = null;
            using var finished = new ManualResetEventSlim();
            var startup = new StaSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(startup);
            _ = start();
            startup.RunUntilComplete();
            finished.Wait();
            failure?.Throw();
            return exitCode;

            async Task start()
            {
                try
                {
                    exitCode = await new Program().Run(arguments);
                }
                catch (Exception exception)
                {
                    failure = ExceptionDispatchInfo.Capture(exception);
                }
                finally
                {
                    await startup.Complete();
                    finished.Set();
                }
            }
        }

        public async Task<int> Run(string[] arguments)
        {
            var paths = new AppPaths();
            var services = new ServiceCollection();
            await new Startup(paths).ConfigureServices(services);
            var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

            var appLog = provider.GetRequiredService<IAppLog>();
            var nativeMessage = provider.GetRequiredService<NativeMessage>();

            if (await provider.GetRequiredService<Installer>().Handle(arguments) is { } exitCode)
            {
                return exitCode;
            }

            using var single = provider.GetRequiredService<SingleInstance>();
            if (!await single.TryAcquire(arguments))
            {
                return 0;
            }

            AppHost host;
            MainWindow window;
            try
            {
                await paths.EnsureCreated();
                await appLog.Initialize(paths.Logs);
                await appLog.Prune();
                host = provider.GetRequiredService<AppHost>();
                window = provider.GetRequiredService<MainWindow>();
            }
            catch (Exception exception)
            {
                appLog.Error("Start fehlgeschlagen", exception);
                await nativeMessage.Show("AxoClient konnte nicht starten", exception.Message);
                return 1;
            }

            var reopen = false;
            await appLog.Info($"AxoClient {provider.GetRequiredService<IAppInfo>().Version} startet");
            try
            {
                await window.Run(arguments);
            }
            catch (Exception exception)
            {
                appLog.Error("Unerwarteter Fehler im Fenster", exception);
                await nativeMessage.Show("AxoClient wurde unerwartet beendet", exception.Message);
                return 1;
            }
            finally
            {
                // Server würden sonst unsichtbar weiterlaufen und ihre Welt sperren. Wer AxoClient währenddessen öffnet, bekommt es gleich danach.
                single.Activated += _ => reopen = true;
                await stopServers(provider.GetRequiredService<ILocalServerManager>(), appLog);
                try
                {
                    await host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
                }
                catch (TimeoutException)
                {
                }
            }

            if (reopen && Environment.ProcessPath is { } executable)
            {
                single.Dispose();
                Process.Start(new ProcessStartInfo(executable) { UseShellExecute = false })?.Dispose();
            }
            return 0;
        }

        private static async Task stopServers(ILocalServerManager servers, IAppLog appLog)
        {
            try
            {
                await servers.StopAll().WaitAsync(TimeSpan.FromSeconds(60));
            }
            catch (Exception exception)
            {
                appLog.Error("Server konnten beim Beenden nicht gestoppt werden", exception);
            }
        }
    }
}
