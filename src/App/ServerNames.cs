using System.Net;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Servers.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.App
{
    public sealed class ServerNames : IServerNames, IDisposable
    {
        private static readonly TimeSpan _syncDelay = TimeSpan.FromSeconds(20);
        private readonly IOnlineClient _online;
        private readonly IAccountManager _accounts;
        private readonly ILocalServerManager _localServers;
        private readonly IRemoteHosts _remoteHosts;
        private readonly IEventHub _events;
        private readonly IAppLog _appLog;
        private readonly SemaphoreSlim _lock = new(1, 1);
        private (string Account, ServerNameList List)? _known;
        private int _syncPlanned;

        public ServerNames(IOnlineClient online, IAccountManager accounts, ILocalServerManager localServers, IRemoteHosts remoteHosts, IEventHub events, IAppLog appLog)
        {
            _online = online;
            _accounts = accounts;
            _localServers = localServers;
            _remoteHosts = remoteHosts;
            _events = events;
            _appLog = appLog;
        }

        public Task Start()
        {
            _events.Published += onEvent;
            planSync();
            return Task.CompletedTask;
        }

        public async Task<ServerNameList> List(CancellationToken cancellationToken)
        {
            if (!_online.CanUse || _accounts.Active?.Uuid is not { } account)
            {
                return ServerNameList.None;
            }

            await _lock.WaitAsync(cancellationToken);
            try
            {
                if (_known is not { } known || known.Account != account)
                {
                    var list = await _online.Send<ServerNameList>(HttpMethod.Get, "/names", cancellationToken: cancellationToken) ?? ServerNameList.None;
                    _known = known = (account, list);
                }

                return known.List;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<ServerName> Set(string serverId, string name, CancellationToken cancellationToken) =>
            await send(serverId, name.Trim().ToLowerInvariant(), await endpoint(serverId, cancellationToken), cancellationToken);

        public async Task Release(string serverId, CancellationToken cancellationToken)
        {
            if ((await List(cancellationToken)).Names.All(entry => entry.Server != serverId))
            {
                return;
            }

            await _online.Send(HttpMethod.Delete, "/names/" + Uri.EscapeDataString(serverId), cancellationToken: cancellationToken);
            forget();
        }

        private async Task<ServerName> send(string serverId, string name, IPEndPoint target, CancellationToken cancellationToken)
        {
            var result = await _online.Send<ServerName>(HttpMethod.Put, "/names/" + Uri.EscapeDataString(serverId),
                new { name, ip = target.Address.ToString(), port = target.Port }, cancellationToken) ?? throw new AxoException("service.error");
            forget();
            return result;
        }

        private void forget()
        {
            _known = null;
            _events.Publish("serverNames.changed");
        }

        private async Task<IPEndPoint> endpoint(string serverId, CancellationToken cancellationToken)
        {
            if (!serverId.Contains('.'))
            {
                var local = (await _localServers.List(cancellationToken)).FirstOrDefault(server => server.Id == serverId) ?? throw new AxoException("servers.notFound");
                return ServerEndpoint.Of(local);
            }

            var remote = (await _remoteHosts.Servers()).FirstOrDefault(server => server["id"]?.GetValue<string>() == serverId) ?? throw new AxoException("remote.offline");
            var host = _remoteHosts.Hosts.FirstOrDefault(view => serverId.StartsWith(view.Id + ".", StringComparison.Ordinal)) ?? throw new AxoException("remote.offline");
            return ServerEndpoint.Of(remote, host);
        }

        private void onEvent(string type, object? data)
        {
            if (type is "servers.changed" or "remoteHosts.changed")
            {
                planSync();
            }
        }

        // Viele Änderungen kurz hintereinander ergeben einen Abgleich.
        private void planSync()
        {
            if (Interlocked.Exchange(ref _syncPlanned, 1) == 0)
            {
                _ = sync();
            }
        }

        // Neue IP vom Anbieter oder anderer Port: der Name soll ohne Zutun weiter stimmen.
        private async Task sync()
        {
            await Task.Delay(_syncDelay);
            Interlocked.Exchange(ref _syncPlanned, 0);
            try
            {
                foreach (var entry in (await List(CancellationToken.None)).Names)
                {
                    await update(entry);
                }
            }
            catch (Exception exception)
            {
                _appLog.Warn("Servernamen konnten nicht abgeglichen werden: " + exception.Message);
            }
        }

        private async Task update(ServerName entry)
        {
            IPEndPoint target;
            try
            {
                target = await endpoint(entry.Server, CancellationToken.None);
            }
            catch (AxoException)
            {
                // Aus, gerade nicht erreichbar oder auf einem anderen PC: dann bleibt der letzte Stand.
                return;
            }

            if (target.Address.ToString() != entry.Ip || target.Port != entry.Port)
            {
                await send(entry.Server, entry.Name, target, CancellationToken.None);
            }
        }

        public void Dispose() => _events.Published -= onEvent;
    }
}
