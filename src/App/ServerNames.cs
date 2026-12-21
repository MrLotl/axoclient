using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Remote.Tunnels;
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
        private readonly TunnelHosts _tunnels;
        private readonly IEventHub _events;
        private readonly IAppLog _appLog;

        // Adressen, auf die von außen niemand kommt. Die muss der Dienst nicht bei jedem Abgleich neu prüfen.
        private readonly ConcurrentDictionary<string, IPEndPoint> _closed = new();
        private readonly SemaphoreSlim _lock = new(1, 1);
        private (string Account, ServerNameList List)? _known;
        private int _syncPlanned;

        public ServerNames(IOnlineClient online, IAccountManager accounts, ILocalServerManager localServers, IRemoteHosts remoteHosts, TunnelHosts tunnels, IEventHub events,
            IAppLog appLog)
        {
            _tunnels = tunnels;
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

        public async Task<ServerName> Set(string serverId, string name, CancellationToken cancellationToken)
        {
            name = name.Trim().ToLowerInvariant();
            var tunnel = await publicTunnel(serverId, cancellationToken);
            var known = (await List(cancellationToken)).Names.Any(entry => entry.Server == serverId && entry.Name == name);
            IPEndPoint? target = null;
            try
            {
                target = await endpoint(serverId, cancellationToken);
            }
            catch (AxoException) when (tunnel != null || known)
            {
                // Ohne offenen Port bleibt der Weg über AxoClient. Ist auch der aus, behält der Server seinen Namen.
            }

            if (target == null && tunnel == null && !known)
            {
                throw new AxoException("serverNames.notOpen");
            }

            return await send(serverId, name, target, tunnel, cancellationToken);
        }

        public async Task Release(string serverId, CancellationToken cancellationToken)
        {
            if ((await List(cancellationToken)).Names.All(entry => entry.Server != serverId))
            {
                return;
            }

            await _online.Send(HttpMethod.Delete, "/names/" + Uri.EscapeDataString(serverId), cancellationToken: cancellationToken);
            forget();
        }

        private async Task<ServerName> send(string serverId, string name, IPEndPoint? target, string? tunnel, CancellationToken cancellationToken)
        {
            var result = await _online.Send<ServerName>(HttpMethod.Put, "/names/" + Uri.EscapeDataString(serverId),
                new { name, ip = target?.Address.ToString(), port = target?.Port, tunnel }, cancellationToken) ?? throw new AxoException("service.error");
            if (target != null && result.Ip.Length == 0)
            {
                _closed[serverId] = target;
            }
            else
            {
                _closed.TryRemove(serverId, out _);
            }

            forget();
            return result;
        }

        private void forget()
        {
            _known = null;
            _events.Publish("serverNames.changed");
        }

        // Auf Server dieses PCs geht es nur über AxoClient, sie haben keine Adresse im Internet.
        private async Task<IPEndPoint?> endpoint(string serverId, CancellationToken cancellationToken)
        {
            if (!serverId.Contains('.'))
            {
                return (await _localServers.List(cancellationToken)).Any(server => server.Id == serverId) ? null : throw new AxoException("servers.notFound");
            }

            var remote = (await _remoteHosts.Servers()).FirstOrDefault(server => server["id"]?.GetValue<string>() == serverId) ?? throw new AxoException("remote.offline");
            var host = _remoteHosts.Hosts.FirstOrDefault(view => serverId.StartsWith(view.Id + ".", StringComparison.Ordinal)) ?? throw new AxoException("remote.offline");
            return ServerEndpoint.Of(remote, host);
        }

        // Die Adresse, über die jeder mit AxoClient beitreten darf, oder null bei "Nur mit Einladung".
        private async Task<string?> publicTunnel(string serverId, CancellationToken cancellationToken)
        {
            var data = JsonSerializer.SerializeToElement(new { id = serverId });
            if (_remoteHosts.Forward("localServers.tunnel", data, cancellationToken) is not { } answer)
            {
                return (await _tunnels.View(serverId)).PublicAddress;
            }

            try
            {
                return (await answer as JsonObject)?["publicAddress"]?.GetValue<string>();
            }
            catch (AxoException) when (_remoteHosts.Hosts.Any(host => host.Online && serverId.StartsWith(host.Id + ".", StringComparison.Ordinal)))
            {
                // Ein älteres Server-Programm kennt das noch nicht.
                return null;
            }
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
            string? tunnel;
            IPEndPoint? target;
            try
            {
                tunnel = await publicTunnel(entry.Server, CancellationToken.None);
                target = await endpoint(entry.Server, CancellationToken.None);
            }
            catch (AxoException)
            {
                // Aus, gerade nicht erreichbar oder auf einem anderen PC: dann bleibt der letzte Stand.
                return;
            }

            if (target == null)
            {
                // Rest aus der Zeit, als AxoClient noch Ports im Router öffnete: Der Name soll nicht mehr auf diesen Anschluss zeigen.
                if (entry.Ip.Length > 0)
                {
                    await send(entry.Server, entry.Name, null, tunnel, CancellationToken.None);
                }

                return;
            }

            var closed = entry.Ip.Length == 0 && _closed.TryGetValue(entry.Server, out var last) && last.Equals(target);
            if (!closed && (target.Address.ToString() != entry.Ip || target.Port != entry.Port))
            {
                await send(entry.Server, entry.Name, target, tunnel, CancellationToken.None);
            }
        }

        public void Dispose() => _events.Published -= onEvent;
    }
}
