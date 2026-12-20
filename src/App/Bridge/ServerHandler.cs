using AxoClient.App.Bridge.Requests;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.DataModel.Social;
using AxoClient.Servers.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.App.Bridge
{
    // Was nur auf diesem PC geht oder ein Fenster braucht. Alles andere teilt sich AxoClient mit dem Server-Programm (ServerRoutes).
    public class ServerHandler : BridgeHandler
    {
        private readonly ServerRoutes _routes;
        private readonly IRemoteHosts _remoteHosts;
        private readonly ILocalServerManager _localServers;
        private readonly IJobManager _jobs;
        private readonly FileRefs _files;
        private readonly IServerImport _serverImport;
        private readonly IServerAdmin _admin;
        private readonly IServerConfigManager _configs;
        private readonly ISocialManager _social;
        private readonly IInboxManager _inbox;
        private readonly IServerNames _names;

        public ServerHandler(
            ServerRoutes routes,
            IRemoteHosts remoteHosts,
            ILocalServerManager localServers,
            IJobManager jobs,
            FileRefs files,
            IServerImport serverImport,
            IServerAdmin admin,
            IServerConfigManager configs,
            ISocialManager social,
            IInboxManager inbox,
            IServerNames names,
            IAppLog appLog,
            ITextHelper textHelper)
            : base(appLog, textHelper)
        {
            _routes = routes;
            _remoteHosts = remoteHosts;
            _localServers = localServers;
            _jobs = jobs;
            _files = files;
            _serverImport = serverImport;
            _admin = admin;
            _configs = configs;
            _social = social;
            _inbox = inbox;
            _names = names;
        }

        public override void Register(MessageRouter router, MainWindow window)
        {
            router.Forward = _remoteHosts.Forward;
            _routes.Register(router);

            router.On("localServers.list", async cancellationToken =>
                (await _localServers.List(cancellationToken)).Concat<object>(await _remoteHosts.Servers()).ToList());

            router.On("console.sources", async () => _routes.ConsoleSources().Concat<object>(await _remoteHosts.ConsoleSources()).ToList());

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

            router.On("localServers.lanAddress", () => Task.FromResult<object?>(ServerNetwork.LanAddress()));

            router.On<ServerInviteData>("localServers.invite", async (request, cancellationToken) =>
            {
                var friends = _social.Friends.Where(friend => friend.Relation == Relation.Friends && request.Recipients.Contains(friend.Uuid)).ToList();
                var names = friends.Select(friend => friend.Name).ToList();
                var (name, version) = await _remoteHosts.Invite(request.Id, request.Whitelist ? names : [])
                    ?? await allowLocal(request.Id, request.Whitelist ? names : [], cancellationToken);
                await _inbox.SendInvite(request.Address.Trim(), name, version, friends.Select(friend => friend.Uuid).ToList(), cancellationToken);
                return null;
            });

            router.On<ModConfigFileData>("serverConfig.reveal", async (request, _) =>
            {
                await OpenInExplorer(await _configs.FullPath(request.Id, request.Path));
                return null;
            });

            router.On("serverNames.list", async cancellationToken => await _names.List(cancellationToken));
            router.On<ServerNameData>("serverNames.set", async (request, cancellationToken) => await _names.Set(request.Id, request.Name, cancellationToken));
            router.On<IdData>("serverNames.release", async (request, cancellationToken) =>
            {
                await _names.Release(request.Id, cancellationToken);
                return null;
            });

            router.On("remoteHosts.list", () => Task.FromResult<object?>(_remoteHosts.Hosts));
            router.On<HostPairData>("remoteHosts.pair", async (request, cancellationToken) => await _remoteHosts.Pair(request.Code, cancellationToken));
            router.On<HostUpdateData>("remoteHosts.update", async (request, _) =>
            {
                await _remoteHosts.Update(request.Id, request.Name, request.Address);
                return null;
            });
            router.On<IdData>("remoteHosts.remove", async (request, _) =>
            {
                await _remoteHosts.Remove(request.Id);
                return null;
            });
            // Beantwortet immer der andere Rechner: die Nachrichten tragen "host" und gehen über Forward hinaus.
            foreach (var type in new[] { "remote.folders", "remote.createFolder", "remote.autostart" })
            {
                router.On(type, () => throw new AxoException("remote.offline"));
            }
        }

        // Erst freischalten, dann Bescheid geben, sonst steht ein Freund vor verschlossener Tür.
        private async Task<(string Name, string Version)> allowLocal(string id, IReadOnlyList<string> names, CancellationToken cancellationToken)
        {
            var server = await _localServers.Get(id, cancellationToken);
            if (names.Count > 0)
            {
                await _admin.AddToWhitelist(id, names, cancellationToken);
            }

            return (server.Name, server.Version);
        }
    }
}
