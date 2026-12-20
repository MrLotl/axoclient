using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.Remote.Security;

namespace AxoClient.Remote.Hosts
{
    public sealed class RemoteHostManager : IRemoteHosts, IDisposable
    {
        private static readonly TimeSpan _listTimeout = TimeSpan.FromSeconds(8);
        private readonly IRelayAccess _access;
        private readonly ITokenStore _tokens;
        private readonly IEventHub _events;
        private readonly IJsonHelper _jsonHelper;
        private readonly ITextHelper _textHelper;
        private readonly IAppLog _appLog;
        private readonly JsonStore<RemoteHostsDocument> _store;
        private readonly ConcurrentDictionary<string, RemoteHost> _hosts = new();
        private readonly ConcurrentDictionary<string, byte[]> _images = new();

        public RemoteHostManager(AppPaths paths, IRelayAccess access, ITokenStore tokens, IEventHub events, IJsonHelper jsonHelper, ITextHelper textHelper,
            IAppLog appLog, IJsonStoreFactory stores)
        {
            _access = access;
            _tokens = tokens;
            _events = events;
            _jsonHelper = jsonHelper;
            _textHelper = textHelper;
            _appLog = appLog;
            _store = stores.Create<RemoteHostsDocument>(paths.Fs, paths.RemoteHostsJson);
        }

        public IReadOnlyList<RemoteHostView> Hosts =>
            _hosts.Values.Select(host => host.View).OrderBy(view => view.Name, StringComparer.OrdinalIgnoreCase).ToList();

        public async Task Start()
        {
            foreach (var entry in (await _store.Load()).Hosts)
            {
                if (await _tokens.GetString(secretKey(entry.Id)) is { } secret)
                {
                    connect(entry, Convert.FromBase64String(secret));
                }
            }
        }

        public async Task<RemoteHostView> Pair(string code, CancellationToken cancellationToken)
        {
            var pairing = PairingCode.Parse(code) ?? throw new AxoException("remote.codeInvalid");
            PairResult result;
            try
            {
                using var link = await RemoteLink.Connect(_access.BaseUrl, pairing.Room.Room, await _access.Token(cancellationToken),
                    PairingCode.KeyId, pairing.Secret, cancellationToken);
                result = (await link.Call("remote.pair", new { name = Environment.MachineName }, cancellationToken)).Deserialize<PairResult>(_jsonHelper.Options)!;
                await link.Close();
            }
            catch (AxoException exception) when (exception.Code is "remote.offline" or "remote.refused" or "remote.busy")
            {
                throw new AxoException("remote.codeUnknown");
            }

            var known = (await _store.Load(cancellationToken)).Hosts.FirstOrDefault(host => host.Id == result.HostId);
            var entry = new RemoteHostEntry
            {
                Id = _textHelper.RequireId(result.HostId),
                Name = known?.Name ?? await _textHelper.Clean(result.Name, 40),
                Address = known?.Address,
                Room = result.Room,
                ClientId = result.ClientId
            };
            _tokens.Set(secretKey(entry.Id), Convert.ToBase64String(result.Secret));
            await remember(entry.Id, entry);
            if (_hosts.TryRemove(entry.Id, out var old))
            {
                old.Dispose();
            }

            return connect(entry, result.Secret).View;
        }

        public async Task Update(string id, string name, string? address)
        {
            var entry = find(id).Entry;
            entry.Name = await _textHelper.Clean(name, 40) is { Length: > 0 } clean ? clean : entry.Name;
            entry.Address = await _textHelper.Clean(address, 253) is { Length: > 0 } custom ? custom : null;
            await remember(id, entry);
            changed();
        }

        public async Task Remove(string id)
        {
            var host = find(id);
            try
            {
                // Der Rechner vergisst den Schlüssel. Ist er gerade nicht da, vergisst ihn wenigstens AxoClient.
                await host.Call("remote.unpair", new { id = host.Entry.ClientId }).WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (Exception exception) when (exception is AxoException or TimeoutException)
            {
            }

            _hosts.TryRemove(id, out _);
            host.Dispose();
            await _tokens.Remove(secretKey(id));
            await remember(id, null);
            changed();
        }

        public Task<IReadOnlyList<JsonObject>> Servers() => collect("localServers.list", (host, server) => host.Adopt(server));

        public Task<IReadOnlyList<JsonObject>> ConsoleSources() => collect("console.sources", (host, source) =>
        {
            source["key"] = host.PrefixKey(source["key"]!.GetValue<string>());
            source["id"] = host.Prefix(source["id"]!.GetValue<string>());
            return source;
        });

        // Fragt alle erreichbaren Rechner gleichzeitig. Antwortet einer nicht, fehlt nur er.
        private async Task<IReadOnlyList<JsonObject>> collect(string type, Func<RemoteHost, JsonObject, JsonObject> adopt)
        {
            return (await Task.WhenAll(_hosts.Values.Where(host => host.View.Online).Select(ask))).SelectMany(list => list).ToList();

            async Task<IReadOnlyList<JsonObject>> ask(RemoteHost host)
            {
                try
                {
                    var list = await host.Call(type, null).WaitAsync(_listTimeout);
                    return list!.AsArray().OfType<JsonObject>().Select(entry => adopt(host, entry.DeepClone().AsObject())).ToList();
                }
                catch (Exception exception) when (exception is AxoException or TimeoutException)
                {
                    _appLog.Warn($"{host.Entry.Name} antwortet nicht auf {type}: {exception.Message}");
                    return [];
                }
            }
        }

        public Task<object?>? Forward(string type, JsonElement data, CancellationToken cancellationToken)
        {
            if (data.ValueKind != JsonValueKind.Object || !isForwarded(type))
            {
                return null;
            }

            if (text(data, "host") is { } hostId)
            {
                return forward(find(hostId), type, change(data, "host", null), cancellationToken);
            }

            if (text(data, "id") is { } id && split(id) is var (host, own))
            {
                return forward(host, type, change(data, "id", own), cancellationToken);
            }

            return text(data, "key") is { } key && splitKey(key) is var (keyHost, ownKey)
                ? forward(keyHost, type, change(data, "key", ownKey), cancellationToken)
                : null;
        }

        // Was ein Fenster oder die Freundesliste braucht, erledigt AxoClient selbst.
        private static bool isForwarded(string type) =>
            type is not ("localServers.invite" or "console.share" or "serverConfig.reveal")
            && (type.StartsWith("localServers.", StringComparison.Ordinal) || type.StartsWith("serverConfig.", StringComparison.Ordinal)
                || type.StartsWith("console.", StringComparison.Ordinal) || type.StartsWith("remote.", StringComparison.Ordinal) || type == "jobs.cancel");

        private static async Task<object?> forward(RemoteHost host, string type, JsonObject data, CancellationToken cancellationToken)
        {
            var result = await host.Call(type, data, cancellationToken);
            if (type == "localServers.save" && result is JsonObject saved)
            {
                saved["id"] = host.Prefix(saved["id"]!.GetValue<string>());
            }

            if (type == "remote.autostart")
            {
                await host.RefreshInfo();
            }

            return result;
        }

        public async Task<string?> Log(string key, int max) =>
            splitKey(key) is var (host, own) ? (await host.Call("console.copy", new { key = own, max }))?.GetValue<string>() ?? "" : null;

        public async Task<(string Name, string Version)?> Invite(string serverId, IReadOnlyList<string> whitelist)
        {
            if (split(serverId) is not var (host, own))
            {
                return null;
            }

            var server = (await host.Call("localServers.list", null))!.AsArray().FirstOrDefault(entry => entry?["id"]?.GetValue<string>() == own)
                ?? throw new AxoException("servers.notFound");
            if (whitelist.Count > 0)
            {
                await host.Call("localServers.addToWhitelist", new { id = own, names = whitelist });
            }

            return (server["name"]!.GetValue<string>(), server["version"]!.GetValue<string>());
        }

        public async Task<byte[]?> Image(string serverId, bool banner, string version)
        {
            var key = $"{serverId}/{banner}/{version}";
            if (_images.TryGetValue(key, out var known))
            {
                return known;
            }

            if (split(serverId) is not var (host, own)
                || (await host.Call("localServers.image", new { id = own, banner }).WaitAsync(_listTimeout))?.GetValue<string>() is not { } base64)
            {
                return null;
            }

            if (_images.Count > 60)
            {
                _images.Clear();
            }

            return _images[key] = Convert.FromBase64String(base64);
        }

        private RemoteHost connect(RemoteHostEntry entry, byte[] secret)
        {
            var host = new RemoteHost(entry, secret, _access, _jsonHelper, _appLog, _events.Publish);
            _hosts[entry.Id] = host;
            _ = host.Run();
            return host;
        }

        private Task remember(string id, RemoteHostEntry? entry) => _store.Update(document =>
        {
            document.Hosts.RemoveAll(host => host.Id == id);
            if (entry != null)
            {
                document.Hosts.Add(entry);
            }

            return Task.CompletedTask;
        });

        private void changed()
        {
            _events.Publish("remoteHosts.changed");
            _events.Publish("servers.changed");
        }

        private RemoteHost find(string id) => _hosts.GetValueOrDefault(id) ?? throw new AxoException("remote.offline");

        private (RemoteHost Host, string Id)? split(string id)
        {
            var dot = id.IndexOf('.');
            return dot > 0 ? (find(id[..dot]), id[(dot + 1)..]) : null;
        }

        private (RemoteHost Host, string Key)? splitKey(string key) =>
            key.StartsWith("server:", StringComparison.Ordinal) && split(key["server:".Length..]) is var (host, id) ? (host, "server:" + id) : null;

        private static string secretKey(string id) => "remote:" + id;

        private static string? text(JsonElement data, string name) =>
            data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        private static JsonObject change(JsonElement data, string name, string? value)
        {
            var copy = JsonNode.Parse(data.GetRawText())!.AsObject();
            copy.Remove(name);
            if (value != null)
            {
                copy[name] = value;
            }

            return copy;
        }

        public void Dispose()
        {
            foreach (var host in _hosts.Values)
            {
                host.Dispose();
            }
        }
    }
}
