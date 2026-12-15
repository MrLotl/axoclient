using AxoClient.App.Bridge.Requests;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Servers.Contract;

namespace AxoClient.App.Bridge
{
    public class ServerHandler : BridgeHandler
    {
        private readonly ILocalServerManager _localServers;
        private readonly IJobManager _jobs;
        private readonly FileRefs _files;
        private readonly IServerImport _serverImport;
        private readonly IServerAdmin _admin;

        public ServerHandler(
            ILocalServerManager localServers,
            IJobManager jobs,
            FileRefs files,
            IServerImport serverImport,
            IServerAdmin admin,
            IAppLog appLog,
            ITextHelper textHelper)
            : base(appLog, textHelper)
        {
            _localServers = localServers;
            _jobs = jobs;
            _files = files;
            _serverImport = serverImport;
            _admin = admin;
        }

        public override void Register(MessageRouter router, MainWindow window)
        {
            router.On("localServers.list", async cancellationToken => await _localServers.List(cancellationToken));
            router.On<SoftwareData>("localServers.versions", async (request, cancellationToken) => await _localServers.Versions(request.Software, cancellationToken));
            router.On("localServers.nextPort", async cancellationToken => await _localServers.NextFreePort(cancellationToken));

            router.On<ServerSaveData>("localServers.save", async (saveRequest, cancellationToken) =>
            {
                var request = new ServerRequest(saveRequest.Name, saveRequest.Software, saveRequest.Version, saveRequest.Port, saveRequest.MaxPlayers, saveRequest.MemoryMb, saveRequest.OpenToInternet, saveRequest.EulaAccepted);
                if (saveRequest.Id == null && saveRequest.ImportRef != null)
                {
                    var folder = await _files.Resolve(saveRequest.ImportRef);
                    return await _jobs.Run("server.import", new TextRef("localServers.import.title", ("name", request.Name)),
                        job => _localServers.Import(request, folder, job));
                }
                return saveRequest.Id == null
                    ? await _localServers.Create(request, cancellationToken)
                    : await _localServers.Update(saveRequest.Id, request, cancellationToken);
            });

            router.On("localServers.inspectFolder", async _ =>
            {
                var folder = await window.OpenFolder("Server-Ordner wählen");
                if (folder == null)
                {
                    return null;
                }

                var serverImportInfo = await _serverImport.Inspect(folder);
                return new { folderRef = await _files.Add(folder), info = serverImportInfo };
            });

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
                await _localServers.SetImage(request.Id, request.Banner, bytes, cancellationToken);
                return null;
            });

            router.On<IdData>("localServers.delete", async (request, cancellationToken) =>
            {
                await _localServers.Delete(request.Id, cancellationToken);
                return null;
            });

            router.On<IdData>("localServers.start", async (request, _) => await StartJob(_localServers.Start(request.Id)));

            router.On<IdData>("localServers.stop", async (request, _) =>
            {
                await _localServers.Stop(request.Id);
                return null;
            });

            router.On<IdData>("localServers.players", async (request, cancellationToken) => await _admin.Players(request.Id, cancellationToken));
            router.On<ServerPlayerActionData>("localServers.playerAction", async (request, cancellationToken) =>
                await _admin.PlayerAction(request.Id, request.Action, request.Name, cancellationToken));
            router.On<IdData>("localServers.properties", async (request, cancellationToken) => await _admin.Properties(request.Id, cancellationToken));
            router.On<ServerPropertiesData>("localServers.saveProperties", async (request, cancellationToken) =>
                await _admin.SaveProperties(request.Id, request.Values, cancellationToken));
            router.On<IdData>("localServers.addons", async (request, cancellationToken) => await _admin.Addons(request.Id, cancellationToken));
            router.On<ServerAddonSearchData>("localServers.searchAddons", async (request, cancellationToken) =>
                await _admin.SearchAddons(request.Id, request.Text, request.Sort, request.Categories ?? [], request.Page, request.PageSize, cancellationToken));
            router.On<ServerAddonData>("localServers.installAddon", async (request, _) =>
            {
                await _jobs.Run("server.addon", new TextRef("localServers.addons.installTitle"), job => _admin.InstallAddon(request.Id, request.ProjectId, request.VersionId, job), request.Id);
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

            router.On<CrashActionData>("localServers.crashAction", async (request, _) =>
            {
                await _localServers.RunCrashAction(request.Id, request.Action, request.File);
                return null;
            });
        }
    }
}
