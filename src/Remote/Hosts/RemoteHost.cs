using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using AxoClient.Common;

namespace AxoClient.Remote.Hosts
{
    // Hält die Verbindung zu einem gekoppelten Rechner und übersetzt zwischen dessen IDs und denen in AxoClient.
    internal sealed class RemoteHost : IDisposable
    {
        private static readonly TimeSpan _minDelay = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan _maxDelay = TimeSpan.FromMinutes(1);
        private readonly IRelayAccess _access;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;
        private readonly byte[] _secret;
        private readonly Action<string, object?> _publish;
        private readonly CancellationTokenSource _stop = new();
        private readonly ConcurrentDictionary<string, JsonObject> _jobs = new();
        private RemoteLink? _link;
        private string? _ownIp;
        private HostInfo? _info;
        private TextRef _problem = new("remote.connecting");

        public RemoteHost(RemoteHostEntry entry, byte[] secret, IRelayAccess access, IJsonHelper jsonHelper, IAppLog appLog, Action<string, object?> publish)
        {
            Entry = entry;
            _secret = secret;
            _access = access;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
            _publish = publish;
        }

        public RemoteHostEntry Entry { get; }

        public RemoteHostView View
        {
            get
            {
                var online = _link != null;
                return new(Entry.Id, Entry.Name, online, online ? null : _problem, address, Entry.Address, _info);
            }
        }

        // Beide hinter demselben Internetanschluss: dann gilt die Adresse im Heimnetz, sonst die öffentliche.
        private string? address =>
            Entry.Address ?? (_info?.PublicIp == null || (_info.PublicIp == _ownIp && _info.LanIp != null) ? _info?.LanIp : _info.PublicIp);

        public async Task Run()
        {
            var delay = _minDelay;
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    await connect();
                    delay = _minDelay;
                }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested)
                {
                    return;
                }
                catch (AxoException exception)
                {
                    setProblem(exception.Text);
                }
                catch (Exception exception)
                {
                    _appLog.Warn($"Verbindung zu {Entry.Name} fehlgeschlagen", exception);
                    setProblem(new TextRef("remote.serviceOffline"));
                }

                try
                {
                    await Task.Delay(delay, _stop.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                delay = delay * 2 > _maxDelay ? _maxDelay : delay * 2;
            }
        }

        private async Task connect()
        {
            using var link = await RemoteLink.Connect(_access.BaseUrl, Entry.Room, await _access.Token(_stop.Token), Entry.ClientId, _secret, _stop.Token);
            link.EventReceived += onEvent;
            _info = (await link.Call("remote.info", null, _stop.Token)).Deserialize<HostInfo>(_jsonHelper.Options);
            _ownIp = link.PublicIp;
            _link = link;
            changed();
            try
            {
                await link.Closed.WaitAsync(_stop.Token);
            }
            finally
            {
                _link = null;
                failJobs();
                setProblem(new TextRef("remote.connecting"));
            }
        }

        public async Task<JsonNode?> Call(string type, object? data, CancellationToken cancellationToken = default)
        {
            var link = _link ?? throw new AxoException(_problem);
            var result = await link.Call(type, data, cancellationToken);
            return JsonNode.Parse(result.GetRawText());
        }

        public async Task RefreshInfo()
        {
            _info = (await Call("remote.info", null)).Deserialize<HostInfo>(_jsonHelper.Options);
            changed();
        }

        public string Prefix(string id) => $"{Entry.Id}.{id}";

        public string PrefixKey(string key) => "server:" + Prefix(key["server:".Length..]);

        // Ergänzt, wo der Server steht, damit die Oberfläche ihn wie jeden anderen behandeln kann.
        public JsonObject Adopt(JsonObject server)
        {
            var id = server["id"]!.GetValue<string>();
            server["id"] = Prefix(id);
            foreach (var key in new[] { "iconUrl", "bannerUrl" })
            {
                if (server[key]?.GetValue<string>() is { } url)
                {
                    server[key] = url.Replace($"/{id}?", $"/{Prefix(id)}?", StringComparison.Ordinal);
                }
            }

            server["host"] = new JsonObject { ["id"] = Entry.Id, ["name"] = Entry.Name, ["address"] = address };
            return server;
        }

        private void onEvent(string type, JsonElement data)
        {
            try
            {
                var node = JsonNode.Parse(data.GetRawText());
                switch (type)
                {
                    case "console.lines":
                        foreach (var line in node!.AsArray().OfType<JsonObject>())
                        {
                            line["key"] = PrefixKey(line["key"]!.GetValue<string>());
                        }

                        break;
                    case "job.changed":
                        adoptJob(node!.AsObject());
                        break;
                    case "server.crashed" or "notify":
                        if (node!["serverId"]?.GetValue<string>() is { } serverId)
                        {
                            node["serverId"] = Prefix(serverId);
                        }

                        break;
                    case "servers.changed" or "tunnels.changed":
                        break;
                    default:
                        return;
                }

                _publish(type, node);
            }
            catch (Exception exception) when (exception is InvalidOperationException or JsonException or NullReferenceException or ArgumentException)
            {
                _appLog.Warn($"Unlesbares Ereignis {type} von {Entry.Name}", exception);
            }
        }

        private void adoptJob(JsonObject job)
        {
            var id = Prefix(job["id"]!.GetValue<string>());
            job["id"] = id;
            if (job["subject"]?.GetValue<string>() is { } subject)
            {
                job["subject"] = Prefix(subject);
            }

            if (job["state"]?.GetValue<string>() == "running")
            {
                _jobs[id] = job;
            }
            else
            {
                _jobs.TryRemove(id, out _);
            }
        }

        // Ohne Verbindung meldet niemand mehr das Ende, der Fortschritt bliebe sonst für immer stehen.
        private void failJobs()
        {
            foreach (var id in _jobs.Keys)
            {
                if (_jobs.TryRemove(id, out var job))
                {
                    var ended = job.DeepClone().AsObject();
                    ended["state"] = "cancelled";
                    _publish("job.changed", ended);
                }
            }
        }

        // Während der Wiederholungen nicht bei jedem Versuch neu melden.
        private void setProblem(TextRef text)
        {
            if (_problem.Code == text.Code && text.Code != "remote.connecting")
            {
                return;
            }

            _problem = text;
            changed();
        }

        private void changed()
        {
            _publish("remoteHosts.changed", null);
            _publish("servers.changed", null);
        }

        public void Dispose() => _stop.Cancel();
    }
}
