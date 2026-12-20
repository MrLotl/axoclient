using AxoClient.Common;
using AxoClient.Remote.Requests;
using AxoClient.Remote.Tunnels;
using AxoClient.Servers.Contract;

namespace AxoClient.Remote
{
    public sealed record ConsoleSource(string Key, string Kind, string Id, bool Running, DateTimeOffset StartedAt);

    // Alle Nachrichten, mit denen die Oberfläche einen Server steuert. AxoClient beantwortet sie für Server auf diesem PC,
    // das Server-Programm (src/Agent) für Server auf dem anderen Rechner.
    public sealed class ServerRoutes
    {
        private readonly ILocalServerManager _servers;
        private readonly IJobManager _jobs;
        private readonly IServerAdmin _admin;
        private readonly IServerPerformance _performance;
        private readonly IServerConfigManager _configs;
        private readonly IProcessRunner _processes;
        private readonly ILogRedactor _logRedactor;
        private readonly TunnelHosts _tunnels;
        private readonly IAppLog _appLog;

        public ServerRoutes(ILocalServerManager servers, IJobManager jobs, IServerAdmin admin, IServerPerformance performance,
            IServerConfigManager configs, IProcessRunner processes, ILogRedactor logRedactor, TunnelHosts tunnels, IAppLog appLog)
        {
            _servers = servers;
            _jobs = jobs;
            _admin = admin;
            _performance = performance;
            _configs = configs;
            _processes = processes;
            _logRedactor = logRedactor;
            _tunnels = tunnels;
            _appLog = appLog;
        }

        public void Register(MessageRouter router)
        {
            registerServers(router);
            registerAddons(router);
            registerConfigs(router);
            registerConsole(router);
            registerTunnels(router);
        }

        private void registerConsole(MessageRouter router)
        {
            router.On<ConsoleData>("console.lines", async (request, _) =>
                await _processes.GetIncludingExited(request.Key) is { } process ? await process.Lines(Math.Clamp(request.Max, 1, 20_000)) : []);

            router.On<ConsoleData>("console.copy", async (request, _) =>
            {
                var process = await _processes.GetIncludingExited(request.Key);
                var lines = process == null ? [] : await process.Lines(Math.Clamp(request.Max, 1, 20_000));
                return await _logRedactor.RedactForSharing(string.Join('\n', lines.Select(logLine => logLine.Text)));
            });
            router.On<CommandData>("console.command", async (request, _) =>
            {
                await _servers.SendCommand(request.Id, request.Command);
                return null;
            });
        }

        // AxoClient fügt hier noch die Konsolen der entfernten Server hinzu, deshalb ohne eigene Nachricht.
        public IReadOnlyList<ConsoleSource> ConsoleSources() => _processes.All.Select(process => new ConsoleSource(process.Key,
            process.Key.StartsWith("server:", StringComparison.Ordinal) ? "server" : "instance",
            process.Key[(process.Key.IndexOf(':') + 1)..], !process.HasExited, process.StartedAt)).ToList();

        private void registerServers(MessageRouter router)
        {
            router.On<SoftwareData>("localServers.versions", async (request, cancellationToken) => await _servers.Versions(request.Software, cancellationToken));
            router.On("localServers.nextPort", async cancellationToken => await _servers.NextFreePort(cancellationToken));
            router.On<ServerImageData>("localServers.setImage", async (request, cancellationToken) =>
            {
                byte[]? bytes;
                try
                {
                    bytes = request.Base64 == null ? null : Convert.FromBase64String(request.Base64);
                }
                catch (FormatException)
                {
                    throw new AxoException("errors.invalidImage");
                }
                await _servers.SetImage(request.Id, request.Banner, bytes, cancellationToken);
                return null;
            });
            router.On<BackdropData>("localServers.setBackdrop", async (request, cancellationToken) =>
            {
                await _servers.SetBackdrop(request.Id, request.GradientOnly, request.PanoramaView, cancellationToken);
                return null;
            });
            router.On<IdData>("localServers.delete", async (request, cancellationToken) =>
            {
                await _servers.Delete(request.Id, cancellationToken);
                return null;
            });
            router.On<IdData>("localServers.start", (request, cancellationToken) =>
            {
                _ = start(request.Id);
                return Task.FromResult<object?>(new { started = true });
            });
            router.On<IdData>("localServers.stop", async (request, _) =>
            {
                await _servers.Stop(request.Id);
                return null;
            });
            router.On<CrashActionData>("localServers.crashAction", async (request, _) =>
            {
                await _servers.RunCrashAction(request.Id, request.Action, request.File);
                return null;
            });
            router.On<IdData>("localServers.players", async (request, cancellationToken) => await _admin.Players(request.Id, cancellationToken));
            router.On<ServerPlayerActionData>("localServers.playerAction", async (request, cancellationToken) =>
                await _admin.PlayerAction(request.Id, request.Action, request.Name, cancellationToken));
            router.On<ServerWhitelistData>("localServers.addToWhitelist", async (request, cancellationToken) =>
            {
                await _admin.AddToWhitelist(request.Id, request.Names, cancellationToken);
                return null;
            });
            router.On<IdData>("localServers.propertiesFile", async (request, cancellationToken) => await _admin.ReadPropertiesFile(request.Id, cancellationToken));
            router.On<ServerFileSaveData>("localServers.savePropertiesFile", async (request, cancellationToken) =>
                await _admin.SavePropertiesFile(request.Id, request.Text, request.Version, cancellationToken));
            router.On<IdData>("localServers.propertiesBackups", async (request, cancellationToken) => await _admin.PropertiesBackups(request.Id, cancellationToken));
            router.On<ServerFileRestoreData>("localServers.restoreProperties", async (request, cancellationToken) =>
                await _admin.RestorePropertiesFile(request.Id, request.Backup, cancellationToken));
            router.On<IdData>("localServers.performance", (request, _) => Task.FromResult<object?>(_performance.History(request.Id)));
        }

        private void registerTunnels(MessageRouter router)
        {
            router.On<IdData>("localServers.tunnel", async (request, _) => await _tunnels.View(request.Id));
            router.On<TunnelSetData>("localServers.setTunnel", async (request, cancellationToken) =>
                await _tunnels.Set(request.Id, request.Enabled, cancellationToken));
            router.On<TunnelSetData>("localServers.setTunnelPublic", async (request, cancellationToken) =>
                await _tunnels.SetPublic(request.Id, request.Enabled, cancellationToken));
        }

        private void registerAddons(MessageRouter router)
        {
            router.On<IdData>("localServers.addons", async (request, cancellationToken) => await _admin.Addons(request.Id, cancellationToken));
            router.On<ServerAddonSearchData>("localServers.searchAddons", async (request, cancellationToken) =>
                await _admin.SearchAddons(request.Id, request.Text, request.Sort, request.Categories ?? [], request.Page, request.PageSize, cancellationToken));
            router.On<ServerAddonData>("localServers.installAddon", async (request, _) =>
            {
                await _jobs.Run("server.addon", new TextRef("localServers.addons.installTitle"), job => _admin.InstallAddon(request.Id, request.ProjectId, request.VersionId, job), request.Id);
                return await _admin.Addons(request.Id);
            });
            router.On<IdData>("localServers.addonUpdates", async (request, cancellationToken) => await _admin.AddonUpdates(request.Id, cancellationToken));
            router.On<ServerAddonUpdatesData>("localServers.updateAddons", async (request, _) =>
            {
                await _jobs.Run("server.addonUpdate", new TextRef("content.updatingAll"), job => _admin.UpdateAddons(request.Id, request.Updates, job), request.Id);
                return await _admin.Addons(request.Id);
            });
            router.On<ServerAddonFileData>("localServers.setAddonEnabled", async (request, cancellationToken) =>
            {
                await _admin.SetAddonEnabled(request.Id, request.File, request.Enabled, cancellationToken);
                return await _admin.Addons(request.Id, cancellationToken);
            });
            router.On<ServerAddonFileData>("localServers.removeAddon", async (request, cancellationToken) =>
            {
                await _admin.RemoveAddon(request.Id, request.File, cancellationToken);
                return await _admin.Addons(request.Id, cancellationToken);
            });
        }

        // Gleiche Nachrichten wie "modConfig.*", nur für die Plugins und Mods eines Servers.
        private void registerConfigs(MessageRouter router)
        {
            router.On<IdData>("serverConfig.list", async (request, cancellationToken) => await _configs.List(request.Id, cancellationToken));
            router.On<ModConfigFileData>("serverConfig.read", async (request, _) => await _configs.Read(request.Id, request.Path));
            router.On<ModConfigSaveData>("serverConfig.save", async (request, _) =>
                await _configs.Save(request.Id, request.Path, request.Text, request.Version));
            router.On<ModConfigFileData>("serverConfig.backups", async (request, _) => await _configs.Backups(request.Id, request.Path));
            router.On<ModConfigRestoreData>("serverConfig.restore", async (request, _) =>
                await _configs.Restore(request.Id, request.Path, request.Backup));
            router.On<ModConfigSearchData>("serverConfig.search", async (request, cancellationToken) =>
                await _configs.Search(request.Id, request.Query, cancellationToken));
        }

        // Der Fortschritt und erwartete Fehler kommen als Job bei der Oberfläche an.
        private async Task start(string id)
        {
            try
            {
                await _servers.Start(id);
            }
            catch (Exception exception) when (exception is AxoException or OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                _appLog.Error("Server-Start fehlgeschlagen", exception);
            }
        }
    }
}
