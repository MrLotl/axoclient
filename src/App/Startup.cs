using AxoClient.Accounts;
using AxoClient.Accounts.Contract;
using AxoClient.App.Bridge;
using AxoClient.App.Overlay;
using AxoClient.App.Shell;
using AxoClient.App.Tray;
using AxoClient.Common;
using AxoClient.Content;
using AxoClient.Content.Contract;
using AxoClient.Diagnostics;
using AxoClient.Diagnostics.Contract;
using AxoClient.Game;
using AxoClient.Game.Contract;
using AxoClient.Import;
using AxoClient.Import.Contract;
using AxoClient.Instances;
using AxoClient.Instances.Contract;
using AxoClient.Integrations;
using AxoClient.Integrations.Contract;
using AxoClient.Launch;
using AxoClient.Launch.Checks;
using AxoClient.Launch.Contract;
using AxoClient.Remote.Tunnels;
using AxoClient.Servers;
using AxoClient.Servers.Contract;
using AxoClient.Settings;
using AxoClient.Settings.Contract;
using AxoClient.Skins;
using AxoClient.Skins.Contract;
using AxoClient.Social;
using AxoClient.Social.Contract;
using AxoClient.Updates;
using AxoClient.Updates.Contract;
using Microsoft.Extensions.DependencyInjection;

namespace AxoClient.App
{
    public class Startup
    {
        private readonly AppPaths _paths;

        public Startup(AppPaths paths)
        {
            _paths = paths;
        }

        public async Task ConfigureServices(IServiceCollection services)
        {
            services.AddSingleton(_paths);
            services.AddSingleton(_paths.Fs);

            await addHelpers(services);
            await addCommon(services);
            await addAccounts(services);
            await addGame(services);
            await addInstances(services);
            await addContent(services);
            await addLaunch(services);
            await addIntegrations(services);
            await addSocial(services);
            await addSkins(services);
            await addServers(services);
            await addDiagnostics(services);
            await addUpdates(services);
            await addApp(services);
            await addHandlers(services);
        }

        private Task addHelpers(IServiceCollection services)
        {
            services.AddSingleton<IAppInfo, AppInfo>();
            services.AddSingleton<IAppLog, AppLog>();
            services.AddSingleton<ILogRedactor, LogRedactor>();
            services.AddSingleton<ITextHelper, TextHelper>();
            services.AddSingleton<IQrCodeHelper, QrCodeHelper>();
            services.AddSingleton<IJsonHelper, JsonHelper>();
            services.AddSingleton<IJsonStoreFactory, JsonStoreFactory>();
            services.AddSingleton<IPathGuard, PathGuard>();
            services.AddSingleton<ISystemInfo, SystemInfo>();
            services.AddSingleton<IAppearance, Appearance>();
            services.AddSingleton<IExceptionHelper, ExceptionHelper>();
            services.AddSingleton<IUrlHelper, UrlHelper>();
            services.AddSingleton<IDirectoryHelper, DirectoryHelper>();
            services.AddSingleton<IHttpHandlerFactory, HttpHandlerFactory>();
            services.AddSingleton<IUuidHelper, UuidHelper>();
            services.AddSingleton<IGameVersionHelper, GameVersionHelper>();
            services.AddSingleton<ILoaderNames, LoaderNames>();
            services.AddSingleton<IContentFolders, ContentFolders>();
            services.AddSingleton<IModScanner, ModScanner>();
            services.AddSingleton<IModMetadataReader, ModMetadataReader>();
            services.AddSingleton<IModCompatibility, ModCompatibility>();
            services.AddSingleton<ISqliteReader, SqliteReader>();
            services.AddSingleton<IImageFormats, ImageFormats>();
            services.AddSingleton<IInstanceRules, InstanceRules>();
            services.AddSingleton<INbtReader, NbtReader>();
            services.AddSingleton<IServerPing, ServerPing>();
            services.AddSingleton<IVersionRange, VersionRange>();
            services.AddSingleton<IJavaArgumentsHelper, JavaArgumentsHelper>();
            services.AddSingleton<IServerImport, ServerImport>();
            services.AddSingleton<IServerLeftovers, ServerLeftovers>();
            services.AddSingleton<ISkinFiles, SkinFiles>();
            services.AddSingleton<IOptionsFile, OptionsFile>();
            services.AddSingleton<IInstallLocation, InstallLocation>();
            return Task.CompletedTask;
        }

        private Task addCommon(IServiceCollection services)
        {
            services.AddSingleton<IEventHub, EventHub>();
            services.AddSingleton<IJobManager, JobManager>();
            services.AddSingleton<ISettingsManager, SettingsManager>();
            services.AddSingleton<IApiClient>(provider => ActivatorUtilities.CreateInstance<ApiClient>(provider,
                provider.GetRequiredService<IHttpHandlerFactory>().Create(), _paths.Fs, _paths.ApiCache));
            services.AddSingleton(provider => provider.GetRequiredService<IApiClient>().Http);
            services.AddSingleton<IDownloadManager, DownloadManager>();
            services.AddSingleton<IProcessRunner, ProcessRunner>();
            services.AddSingleton<IActivityTracker, ActivityTracker>();
            return Task.CompletedTask;
        }

        private Task addAccounts(IServiceCollection services)
        {
            services.AddSingleton<ITokenStore>(provider => ActivatorUtilities.CreateInstance<TokenStore>(provider, _paths.Fs, _paths.TokensFile));
            services.AddSingleton<IDevAuthProvider, DevAuthProvider>();
            services.AddSingleton<IAuthProvider, MicrosoftAuthProvider>();
            if (Environment.GetEnvironmentVariable("AXOCLIENT_DEV") == "1")
            {
                services.AddSingleton<IAuthProvider>(provider => provider.GetRequiredService<IDevAuthProvider>());
            }
            services.AddSingleton<IAccountManager, AccountManager>();
            return Task.CompletedTask;
        }

        private Task addGame(IServiceCollection services)
        {
            services.AddSingleton<IVersionManager, VersionManager>();
            services.AddSingleton<ILoaderInstaller, FabricLoader>();
            services.AddSingleton<ILoaderInstaller, QuiltLoader>();
            services.AddSingleton<ILoaderInstaller, ForgeLoader>();
            services.AddSingleton<ILoaderInstaller, NeoForgeLoader>();
            services.AddSingleton<ILoaderManager, LoaderManager>();
            services.AddSingleton<IJavaManager, JavaManager>();
            services.AddSingleton<IMinecraftInstaller, MinecraftInstaller>();
            services.AddSingleton<IAxoModInstaller, AxoModInstaller>();
            services.AddSingleton<IPanoramaManager, PanoramaManager>();
            return Task.CompletedTask;
        }

        private Task addInstances(IServiceCollection services)
        {
            services.AddSingleton<IInstanceManager, InstanceManager>();
            services.AddSingleton<IWorldManager, WorldManager>();
            services.AddSingleton<IScreenshotManager, ScreenshotManager>();
            services.AddSingleton<ISyncMerge, SyncMerge>();
            services.AddSingleton<IKeybindConflicts, KeybindConflicts>();
            services.AddSingleton<ISettingsSync, SettingsSync>();
            services.AddSingleton<IServerListManager, ServerListManager>();
            services.AddSingleton<IInstanceBackup, InstanceBackup>();
            services.AddSingleton<IInstanceSnapshots, InstanceSnapshots>();
            services.AddSingleton<IPlaceTracker, PlaceTracker>();
            services.AddSingleton<IPlaytimeStats, PlaytimeStats>();
            services.AddSingleton<IPerformanceProfiles, PerformanceProfiles>();
            return Task.CompletedTask;
        }

        private Task addContent(IServiceCollection services)
        {
            services.AddSingleton<IModrinthProvider, ModrinthProvider>();
            services.AddSingleton<IContentProvider>(provider => provider.GetRequiredService<IModrinthProvider>());
            services.AddSingleton<IContentProvider>(provider => ActivatorUtilities.CreateInstance<CurseForgeProvider>(provider,
                provider.GetRequiredService<IAppInfo>().ServiceUrl, AppInfo.CurseForgeEnabled));
            services.AddSingleton<IContentProviders, ContentProviders>();
            services.AddSingleton<IContentManager, ContentManager>();
            services.AddSingleton<IDatapackManager, DatapackManager>();
            services.AddSingleton<IConfigFileStore, ConfigFileStore>();
            services.AddSingleton<IConfigFolderReader, ConfigFolderReader>();
            services.AddSingleton<IModConfigManager, ModConfigManager>();
            services.AddSingleton<IShaderOptionsManager, ShaderOptionsManager>();
            services.AddSingleton<IUpdateScanner, UpdateScanner>();
            services.AddSingleton<IWorkingStates, WorkingStates>();
            services.AddSingleton<IModBundles, ModBundles>();
            services.AddSingleton<IModpackManager, ModpackManager>();
            services.AddSingleton<IForeignScanner, ForeignScanner>();
            services.AddSingleton<IForeignImporter, ForeignImporter>();
            services.AddSingleton<IInstanceTransfer, InstanceTransfer>();
            return Task.CompletedTask;
        }

        private Task addLaunch(IServiceCollection services)
        {
            services.AddSingleton<LaunchPromptBridge>();
            services.AddSingleton<ILaunchPrompt>(provider => provider.GetRequiredService<LaunchPromptBridge>());

            services.AddSingleton<ILaunchCheck, AccountCheck>();
            services.AddSingleton<ILaunchCheck, InternetCheck>();
            services.AddSingleton<ILaunchCheck, DiskSpaceCheck>();
            services.AddSingleton<ILaunchCheck, AlreadyRunningCheck>();
            services.AddSingleton<ILaunchCheck, GameFilesCheck>();
            services.AddSingleton<ILaunchCheck, JavaCheck>();
            services.AddSingleton<ILaunchCheck, ContentFilesCheck>();
            services.AddSingleton<ILaunchCheck, UnknownFilesCheck>();
            services.AddSingleton<ILaunchCheck, DuplicateModCheck>();
            services.AddSingleton<ILaunchCheck, MalwareCheck>();
            services.AddSingleton<ILaunchCheck, KeyConflictsCheck>();
            services.AddSingleton<ILaunchCheck, AxoModCheck>();
            services.AddSingleton<ILaunchCheck, JoinRelayCheck>();
            services.AddSingleton<ILaunchCheck, CompatibilityCheck>();
            services.AddSingleton<ILaunchCheck, MemoryCheck>();
            services.AddSingleton<ILaunchCheck, JavaArgsCheck>();
            services.AddSingleton<ILaunchPipeline, LaunchPipeline>();

            services.AddSingleton<ICrashAnalyzer, CrashAnalyzer>();
            services.AddSingleton<IStorageManager, StorageManager>();
            services.AddSingleton<ICrashActions, CrashActions>();

            services.AddSingleton<SocialHookProxy>();
            services.AddSingleton<IGameLaunchHook>(provider => provider.GetRequiredService<IGameActivity>());
            services.AddSingleton<IGameLaunchHook>(provider => provider.GetRequiredService<IAxoModBridge>());
            services.AddSingleton<IGameLaunchHook>(provider => provider.GetRequiredService<IPlaceTracker>());
            services.AddSingleton<IGameLaunchHook>(provider => provider.GetRequiredService<ISettingsSync>());
            services.AddSingleton<IGameLaunchHook>(provider => provider.GetRequiredService<SocialHookProxy>());
            services.AddSingleton<IGameLaunchHook>(provider => provider.GetRequiredService<IPerformanceTracker>());
            services.AddSingleton<IGameLauncher, GameLauncher>();
            return Task.CompletedTask;
        }

        private Task addIntegrations(IServiceCollection services)
        {
            services.AddSingleton<IGameActivity, GameActivity>();
            services.AddSingleton<IAxoModBridge, AxoModBridge>();
            services.AddSingleton<IPerformanceTracker, PerformanceTracker>();
            services.AddSingleton<IDiscordIntegration, DiscordIntegration>();
            services.AddSingleton<ILiveChannel, LiveChannel>();
            services.AddSingleton<IEmoteLibrary, EmoteLibrary>();
            services.AddSingleton<IIngameLink, IngameLink>();
            return Task.CompletedTask;
        }

        private Task addSocial(IServiceCollection services)
        {
            services.AddSingleton<INotificationManager, NotificationManager>();
            services.AddSingleton<IOnlineClient, OnlineClient>();
            services.AddSingleton<IPushChannel, PushChannel>();
            services.AddSingleton<ISocialManager, SocialManager>();
            services.AddSingleton<IInstanceRecipes, InstanceRecipes>();
            services.AddSingleton<IInboxManager, InboxManager>();
            services.AddSingleton<IChatCrypto, ChatCrypto>();
            services.AddSingleton<ChatKeys>();
            services.AddSingleton<IChatKeys>(provider => provider.GetRequiredService<ChatKeys>());
            services.AddSingleton<ISealedContent, SealedContent>();
            services.AddSingleton<IRecipePreviews, RecipePreviews>();
            services.AddSingleton<IReleaseAdmin, ReleaseAdmin>();
            services.AddSingleton<IChatManager, ChatManager>();
            services.AddSingleton<IPartyManager, PartyManager>();
            services.AddSingleton<ISharedInstanceManager, SharedInstanceManager>();
            services.AddSingleton<IDeviceManager, DeviceManager>();
            services.AddSingleton<IModerationManager, ModerationManager>();
            return Task.CompletedTask;
        }

        private Task addSkins(IServiceCollection services)
        {
            services.AddSingleton<IMojangApi, MojangApi>();
            services.AddSingleton<ISkinManager, SkinManager>();
            services.AddSingleton<ICapeManager, CapeManager>();
            services.AddSingleton<IAxoCapeManager, AxoCapeManager>();
            return Task.CompletedTask;
        }

        private Task addServers(IServiceCollection services)
        {
            services.AddSingleton<IServerSoftware, VanillaServer>();
            services.AddSingleton<IServerSoftware, PaperServer>();
            services.AddSingleton<IServerSoftware, FabricServer>();
            services.AddSingleton<IServerSoftware, VelocityServer>();
            services.AddSingleton<IServerJava, ServerJava>();
            services.AddSingleton<IPortForwarding, PortForwarding>();
            services.AddSingleton<ILocalServerManager, LocalServerManager>();
            services.AddSingleton<IServerPerformance, ServerPerformance>();
            services.AddSingleton<IServerAdmin, ServerAdmin>();
            services.AddSingleton<IServerConfigManager, ServerConfigManager>();
            services.AddSingleton<ServerRoutes>();
            services.AddSingleton<IRelayAccess, RelayAccess>();
            services.AddSingleton<IRemoteHosts, RemoteHostManager>();
            services.AddSingleton<IServerNames, ServerNames>();
            services.AddSingleton(provider => new TunnelRelay(provider.GetRequiredService<IRelayAccess>().BaseUrl));
            services.AddSingleton<TunnelHosts>();
            services.AddSingleton<ITunnelNames, TunnelNames>();
            services.AddSingleton<ITunnelProxy, TunnelProxy>();
            return Task.CompletedTask;
        }

        private Task addDiagnostics(IServiceCollection services)
        {
            services.AddSingleton<IDiagnosticCheck, SystemDiagnostic>();
            services.AddSingleton<IDiagnosticCheck, PathDiagnostic>();
            services.AddSingleton<IDiagnosticCheck, JavaDiagnostic>();
            services.AddSingleton<IDiagnosticCheck, NetworkDiagnostic>();
            services.AddSingleton<IDiagnosticCheck, LauncherFilesDiagnostic>();
            services.AddSingleton<IDiagnosticCheck, AccountDiagnostic>();
            services.AddSingleton<IDiagnosticCheck, InstancesDiagnostic>();
            services.AddSingleton<IDiagnosticsManager, DiagnosticsManager>();
            return Task.CompletedTask;
        }

        private Task addUpdates(IServiceCollection services)
        {
            services.AddSingleton<IUpdateManager>(provider => ActivatorUtilities.CreateInstance<UpdateManager>(provider,
                new Func<bool>(() => provider.GetRequiredService<IProcessRunner>().AnyRunning())));
            return Task.CompletedTask;
        }

        private Task addApp(IServiceCollection services)
        {
            services.AddSingleton<NativeMessage>();
            services.AddSingleton<Installer>();
            services.AddSingleton<SingleInstance>();
            services.AddSingleton<AppHost>();
            services.AddSingleton<MainWindow>();
            services.AddSingleton<SchemeHandler>();
            services.AddSingleton<UiServer>();
            services.AddSingleton<BrowserSessions>();
            services.AddSingleton<FileRefs>();
            services.AddSingleton<WindowChrome>();
            services.AddSingleton<GameWindow>();
            services.AddSingleton<ToastTexts>();
            services.AddSingleton<ShortcutFactory>();
            services.AddSingleton<JumpList>();
            services.AddSingleton<TaskbarProgress>();
            services.AddSingleton<TrayTheme>();
            services.AddSingleton<TrayIconPainter>();
            services.AddSingleton<PlayerHeads>();
            services.AddSingleton<TrayMenuBuilder>();
            services.AddSingleton<ToastBuilder>();
            services.AddSingleton<TrayIcon>();
            services.AddSingleton<McFontLoader>();
            services.AddSingleton<OverlayRenderer>();
            services.AddSingleton<PrivateOverlay>();
            return Task.CompletedTask;
        }

        private Task addHandlers(IServiceCollection services)
        {
            services.AddSingleton<BridgeHandler, AppHandler>();
            services.AddSingleton<BridgeHandler, AccountHandler>();
            services.AddSingleton<BridgeHandler, InstanceHandler>();
            services.AddSingleton<BridgeHandler, ContentHandler>();
            services.AddSingleton<BridgeHandler, LaunchHandler>();
            services.AddSingleton<BridgeHandler, ServerHandler>();
            services.AddSingleton<BridgeHandler, SkinHandler>();
            services.AddSingleton<BridgeHandler, EmoteHandler>();
            services.AddSingleton<BridgeHandler, SocialHandler>();
            services.AddSingleton<BridgeHandler, CommunityHandler>();
            services.AddSingleton<BridgeHandler, SettingsHandler>();
            services.AddSingleton<BridgeHandler, ImportHandler>();
            services.AddSingleton<BridgeHandler, StatsHandler>();
            services.AddSingleton<BridgeHandler, ModConfigHandler>();
            services.AddSingleton<BridgeHandler, ShaderOptionsHandler>();
            return Task.CompletedTask;
        }
    }
}
