using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Launch;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;

namespace AxoClient.Instances
{
    public sealed partial class PlaceTracker : IGameLaunchHook, IPlaceTracker
    {
        private readonly AppPaths _paths;
        private readonly ITextHelper _textHelper;
        private readonly IAppLog _appLog;
        private readonly IJsonStoreFactory _jsonStoreFactory;

        private sealed class Session
        {
            public required LaunchContext Context { get; init; }
            public Action<LogLine>? Handler { get; set; }
            public string? Kind { get; set; }
            public string? Id { get; set; }
            public DateTimeOffset Since { get; set; }
        }

        private readonly ConcurrentDictionary<RunningProcess, Session> _sessions = new();
        private readonly SemaphoreSlim _write = new(1, 1);

        private readonly ITunnelProxy _tunnels;

        public PlaceTracker(AppPaths paths, ITextHelper textHelper, IAppLog appLog, IJsonStoreFactory jsonStoreFactory, ITunnelProxy tunnels)
        {
            _tunnels = tunnels;
            _paths = paths;
            _textHelper = textHelper;
            _appLog = appLog;
            _jsonStoreFactory = jsonStoreFactory;
        }

        async Task IGameLaunchHook.OnStarted(LaunchContext context, RunningProcess process)
        {
            var session = new Session { Context = context };
            if (context.QuickPlay?.Server is { Length: > 0 } server)
            {
                await open(session, "server", server);
            }

            session.Handler = line => _ = onLine(session, line);
            process.LineReceived += session.Handler;
            _sessions[process] = session;
        }

        async Task IGameLaunchHook.OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
            if (!_sessions.TryRemove(process, out var session))
            {
                return;
            }

            if (session.Handler != null)
            {
                process.LineReceived -= session.Handler;
            }

            await close(session);
        }

        private async Task onLine(Session session, LogLine line)
        {
            var text = line.Text;
            if (connecting().Match(text) is { Success: true } connect)
            {
                var port = int.TryParse(connect.Groups[2].Value, out var parsed) ? parsed : 25565;
                await close(session);
                await open(session, "server", _tunnels.Original(port == 25565 ? connect.Groups[1].Value : $"{connect.Groups[1].Value}:{port}"));
            }
            else if (text.Contains("Starting integrated minecraft server", StringComparison.Ordinal))
            {
                await close(session);
                await open(session, "world", null);
            }
            else if (text.Contains("Stopping singleplayer server", StringComparison.Ordinal)
                     || session.Kind == "server" && (text.Contains("Disconnecting from server", StringComparison.Ordinal)
                                                     || text.Contains("[CHAT] Disconnected", StringComparison.Ordinal)))
            {
                await close(session);
            }
        }

        private Task open(Session session, string kind, string? id)
        {
            session.Kind = kind;
            session.Id = id;
            session.Since = DateTimeOffset.Now;
            return Task.CompletedTask;
        }

        private async Task close(Session session)
        {
            if (session.Kind == null)
            {
                return;
            }

            var kind = session.Kind;
            var id = session.Id ?? (kind == "world" ? await findWorld(session.Context.GameDir, session.Since) : null);
            var start = session.Since;
            var end = DateTimeOffset.Now;
            session.Kind = null;
            session.Id = null;
            if (id == null || end - start < TimeSpan.FromSeconds(5))
            {
                return;
            }

            _ = save(session.Context.Instance.Id, kind, id, (long)(end - start).TotalSeconds, end);
        }

        private Task<string?> findWorld(string gameDirectory, DateTimeOffset since)
        {
            try
            {
                var saves = Path.Combine(gameDirectory, "saves");
                if (!Directory.Exists(saves))
                {
                    return Task.FromResult<string?>(null);
                }

                return Task.FromResult(new DirectoryInfo(saves).EnumerateDirectories()
                    .Select(directory => (Dir: directory, Lock: new FileInfo(Path.Combine(directory.FullName, "session.lock"))))
                    .Where(world => world.Lock.Exists && world.Lock.LastWriteTimeUtc >= since.UtcDateTime.AddSeconds(-10))
                    .OrderByDescending(world => world.Lock.LastWriteTimeUtc)
                    .Select(world => world.Dir.Name)
                    .FirstOrDefault());
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return Task.FromResult<string?>(null);
            }
        }

        private async Task save(string instanceId, string kind, string id, long seconds, DateTimeOffset end)
        {
            await _write.WaitAsync();
            try
            {
                await _jsonStoreFactory.Create<PlacesLog>(_paths.Fs, await _paths.PlacesJson(instanceId)).Update(log =>
                {
                    var entry = log.Places.FirstOrDefault(place => place.Kind == kind && string.Equals(place.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (entry == null)
                    {
                        log.Places.Add(entry = new PlaceEntry { Kind = kind, Id = id });
                    }

                    entry.Seconds += seconds;
                    entry.LastPlayed = end;
                    return Task.CompletedTask;
                });
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or AxoException)
            {
                _appLog.Warn("Spielzeit pro Ort konnte nicht gespeichert werden", exception);
            }
            finally
            {
                _write.Release();
            }
        }

        public async Task<PlacesLog> Load(string instanceId, CancellationToken cancellationToken = default) =>
            await _jsonStoreFactory.Create<PlacesLog>(_paths.Fs, await _paths.PlacesJson(_textHelper.RequireId(instanceId))).Load(cancellationToken);

        [GeneratedRegex(@"Connecting to ([A-Za-z0-9.\-]+), (\d{1,5})")]
        private partial Regex connecting();
    }
}
