using AxoClient.Common;
using AxoClient.Content;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Game;
using AxoClient.Game;
using AxoClient.Game.Contract;
using AxoClient.Instances;
using AxoClient.Instances.Contract;
using AxoClient.Launch;
using AxoClient.Launch.Contract;
using AxoClient.Remote;
using AxoClient.Remote.Tunnels;
using AxoClient.Servers;
using AxoClient.Servers.Contract;
using Microsoft.Extensions.DependencyInjection;

namespace AxoClient.Agent
{
    // Derselbe Servercode wie in AxoClient, ohne alles, was mit Fenstern, Konten und dem Spiel zu tun hat.
    public static class AgentServices
    {
        public static ServiceProvider Create(AgentFolders folders, string relayUrl)
        {
            var paths = new AppPaths(folders.Data) { Servers = folders.Servers };
            var services = new ServiceCollection();
            services.AddSingleton(paths);
            services.AddSingleton(paths.Fs);

            services.AddSingleton<IAppInfo, AppInfo>();
            services.AddSingleton<IAppLog, AppLog>();
            services.AddSingleton<ILogRedactor, LogRedactor>();
            services.AddSingleton<ITextHelper, TextHelper>();
            services.AddSingleton<IJsonHelper, JsonHelper>();
            services.AddSingleton<IJsonStoreFactory, JsonStoreFactory>();
            services.AddSingleton<IPathGuard, PathGuard>();
            services.AddSingleton<ISystemInfo, SystemInfo>();
            services.AddSingleton<IExceptionHelper, ExceptionHelper>();
            services.AddSingleton<IUrlHelper, UrlHelper>();
            services.AddSingleton<IHttpHandlerFactory, HttpHandlerFactory>();
            services.AddSingleton<IEventHub, EventHub>();
            services.AddSingleton<IJobManager, JobManager>();
            services.AddSingleton<IApiClient>(provider => ActivatorUtilities.CreateInstance<ApiClient>(provider,
                provider.GetRequiredService<IHttpHandlerFactory>().Create(), paths.Fs, paths.ApiCache));
            services.AddSingleton<IDownloadManager, DownloadManager>();
            services.AddSingleton<IProcessRunner, ProcessRunner>();
            services.AddSingleton<IActivityTracker, ActivityTracker>();

            services.AddSingleton<IGameVersionHelper, GameVersionHelper>();
            services.AddSingleton<IVersionManager, VersionManager>();
            services.AddSingleton<IJavaManager, NoGameJava>();
            services.AddSingleton<IImageFormats, ImageFormats>();
            services.AddSingleton<ICrashAnalyzer, CrashAnalyzer>();
            services.AddSingleton<IConfigFileStore, ConfigFileStore>();
            services.AddSingleton<IConfigFolderReader, ConfigFolderReader>();

            services.AddSingleton<IServerSoftware, VanillaServer>();
            services.AddSingleton<IServerSoftware, PaperServer>();
            services.AddSingleton<IServerSoftware, FabricServer>();
            services.AddSingleton<IServerSoftware, VelocityServer>();
            services.AddSingleton<IServerJava, ServerJava>();
            services.AddSingleton<IServerImport, ServerImport>();
            services.AddSingleton<IServerLeftovers, ServerLeftovers>();
            services.AddSingleton<IPortForwarding, PortForwarding>();
            services.AddSingleton<ILocalServerManager, LocalServerManager>();
            services.AddSingleton<IServerPerformance, ServerPerformance>();
            services.AddSingleton<IServerAdmin, ServerAdmin>();
            services.AddSingleton<IServerConfigManager, ServerConfigManager>();

            services.AddSingleton(new TunnelRelay(relayUrl));
            services.AddSingleton<TunnelHosts>();
            services.AddSingleton<ServerRoutes>();
            services.AddSingleton<HostRoutes>();
            services.AddSingleton<Autostart>();
            services.AddSingleton<AgentState>();
            services.AddSingleton(provider => ActivatorUtilities.CreateInstance<PairingSession>(provider, relayUrl));
            return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
        }

        // Hier ist kein Minecraft installiert, dessen Java man mitbenutzen könnte. Das Programm lädt immer sein eigenes.
        private sealed class NoGameJava : IJavaManager
        {
            public Task<int> RequiredMajor(string versionId) => throw new NotSupportedException();

            public Task<IReadOnlyList<JavaRuntime>> FindAll(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<JavaRuntime>>([]);

            public Task<int?> ReadMajor(string javawPath, CancellationToken cancellationToken = default) => Task.FromResult<int?>(null);

            public Task<bool> IsCompatible(int javaMajor, int required) => Task.FromResult(javaMajor >= required);
        }
    }
}
