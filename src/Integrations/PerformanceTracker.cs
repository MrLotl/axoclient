using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Launch;
using AxoClient.DataModel.Stats;
using AxoClient.Integrations.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.Integrations
{
    /// <summary>
    /// Die AxoMod meldet alle 30 Sekunden die Bildrate jeder Sekunde, in der man in der Welt ohne offenes Menü war
    /// (Nachricht <c>perf</c>). Nach dem Spielen landet die Sitzung in <c>performance.json</c>. Ist die erste Sitzung nach
    /// einer Änderung an Mods oder Shadern deutlich langsamer als die davor, gibt es eine Benachrichtigung.
    /// </summary>
    public sealed class PerformanceTracker : IPerformanceTracker
    {
        /// <summary>Mindestens eine Minute in der Welt, sonst sagt die Messung nichts.</summary>
        private const int MinSamples = 60;

        /// <summary>Höchstens gut vier Stunden Sekundenwerte je Sitzung.</summary>
        private const int MaxSamples = 15_000;
        private const int MaxSessions = 30;

        /// <summary>Ab so viel Prozent weniger Bildrate wird gemeldet.</summary>
        private const int DropPercent = 20;

        private sealed class Session
        {
            public required LaunchContext Context { get; init; }
            public required string ModSet { get; init; }
            public required List<string> Mods { get; init; }
            public List<int> Samples { get; } = [];
        }

        private readonly AppPaths _paths;
        private readonly IAxoModBridge _bridge;
        private readonly INotificationManager _notifications;
        private readonly IJsonStoreFactory _jsonStoreFactory;
        private readonly IAppLog _appLog;
        private readonly ConcurrentDictionary<string, Session> _sessions = new();
        private readonly SemaphoreSlim _write = new(1, 1);
        private int _subscribed;

        public PerformanceTracker(AppPaths paths, IAxoModBridge bridge, INotificationManager notifications, IJsonStoreFactory jsonStoreFactory, IAppLog appLog)
        {
            _paths = paths;
            _bridge = bridge;
            _notifications = notifications;
            _jsonStoreFactory = jsonStoreFactory;
            _appLog = appLog;
        }

        private string logPath(string instanceId) => Path.Combine(_paths.Instance(instanceId), "performance.json");

        public async Task<PerformanceLog> Load(string instanceId, CancellationToken cancellationToken = default) =>
            await _jsonStoreFactory.Create<PerformanceLog>(_paths.Fs, logPath(instanceId)).Load(cancellationToken);

        void IGameLaunchHook.OnStarted(LaunchContext context, RunningProcess process)
        {
            if (Interlocked.Exchange(ref _subscribed, 1) == 0)
            {
                _bridge.MessageReceived += onMessage;
            }

            var mods = ActiveContent(context.Content);
            _sessions[context.Instance.Id] = new Session { Context = context, ModSet = Fingerprint(context.Content), Mods = mods };
        }

        void IGameLaunchHook.OnExited(LaunchContext context, RunningProcess process, int exitCode, bool crashed)
        {
            if (!_sessions.TryRemove(context.Instance.Id, out var session))
            {
                return;
            }

            int[] samples;
            lock (session.Samples)
            {
                samples = session.Samples.ToArray();
            }

            if (samples.Length < MinSamples)
            {
                return;
            }

            _ = Task.Run(() => save(session, process.StartedAt, samples));
        }

        private void onMessage(string instanceId, string type, JsonElement data)
        {
            if (type != "perf" || !_sessions.TryGetValue(instanceId, out var session) || data.ValueKind != JsonValueKind.Object
                || !data.TryGetProperty("fps", out var values) || values.ValueKind != JsonValueKind.Array || values.GetArrayLength() > 120)
            {
                return;
            }

            lock (session.Samples)
            {
                foreach (var value in values.EnumerateArray())
                {
                    if (session.Samples.Count < MaxSamples && value.TryGetInt32(out var fps) && fps is >= 0 and <= 5000)
                    {
                        session.Samples.Add(fps);
                    }
                }
            }
        }

        private async Task save(Session session, DateTimeOffset startedAt, int[] samples)
        {
            var context = session.Context;
            var entry = new PerformanceSession
            {
                StartedAt = startedAt,
                Minutes = samples.Length / 60,
                AverageFps = (int)Math.Round(samples.Average()),
                LowFps = Percentile(samples, 5),
                ModSet = session.ModSet,
                ModCount = session.Mods.Count,
                MemoryMb = context.MemoryMb,
                Profile = context.Instance.PerformanceProfile
            };
            try
            {
                PerformanceDrop? drop = null;
                await _write.WaitAsync();
                try
                {
                    await _jsonStoreFactory.Create<PerformanceLog>(_paths.Fs, logPath(context.Instance.Id)).Update(log =>
                    {
                        Add(log, entry, session.Mods);
                        drop = FindDrop(log, entry);
                    });
                }
                finally
                {
                    _write.Release();
                }

                if (drop != null)
                {
                    _notifications.Add("performanceDrop", new TextRef(drop.Added.Count > 0 ? "notifications.performanceDropAdded" : "notifications.performanceDrop",
                            ("name", context.Instance.Name), ("percent", drop.Percent), ("before", drop.BeforeFps), ("after", drop.AfterFps),
                            ("mods", string.Join(", ", drop.Added.Take(3)))),
                        new Dictionary<string, object?> { ["instanceId"] = context.Instance.Id }, $"performance-{context.Instance.Id}");
                }
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or AxoException)
            {
                _appLog.Warn("Bildrate konnte nicht gespeichert werden", exception);
            }
        }

        /// <summary>Sitzung anhängen, alte Sitzungen und nicht mehr benutzte Mod-Listen wegräumen.</summary>
        internal void Add(PerformanceLog log, PerformanceSession entry, List<string> mods)
        {
            log.Sessions.Add(entry);
            log.ModSets[entry.ModSet] = mods;
            if (log.Sessions.Count > MaxSessions)
            {
                log.Sessions.RemoveRange(0, log.Sessions.Count - MaxSessions);
            }

            var used = log.Sessions.Select(session => session.ModSet).ToHashSet();
            foreach (var key in log.ModSets.Keys.Where(key => !used.Contains(key)).ToList())
            {
                log.ModSets.Remove(key);
            }
        }

        /// <summary>
        /// Ist <paramref name="latest"/> die erste Sitzung mit diesen Mods und deutlich langsamer als die (bis zu drei) letzten
        /// Sitzungen mit den Mods davor? Ein anderes Leistungsprofil erklärt den Unterschied selbst und zählt nicht.
        /// </summary>
        internal PerformanceDrop? FindDrop(PerformanceLog log, PerformanceSession latest)
        {
            var earlier = log.Sessions.Where(session => !ReferenceEquals(session, latest)).ToList();
            if (latest.Minutes < 3 || earlier.Count == 0 || earlier.Any(session => session.ModSet == latest.ModSet))
            {
                return null;
            }

            var before = earlier[^1];
            if (before.Profile != latest.Profile)
            {
                return null;
            }

            var baseline = earlier.Where(session => session.ModSet == before.ModSet).TakeLast(3).ToList();
            if (baseline.Sum(session => session.Minutes) < 3)
            {
                return null;
            }

            var beforeFps = Percentile(baseline.Select(session => session.AverageFps).ToArray(), 50);
            if (beforeFps <= 0)
            {
                return null;
            }

            var percent = (int)Math.Round((beforeFps - latest.AverageFps) * 100.0 / beforeFps);
            if (percent < DropPercent)
            {
                return null;
            }

            var now = log.ModSets.GetValueOrDefault(latest.ModSet) ?? [];
            var then = log.ModSets.GetValueOrDefault(before.ModSet) ?? [];
            return new PerformanceDrop(percent, beforeFps, latest.AverageFps,
                now.Except(then, StringComparer.OrdinalIgnoreCase).ToList(), then.Except(now, StringComparer.OrdinalIgnoreCase).ToList());
        }

        /// <summary>Namen der aktiven Mods (ohne die AxoMod) und Shader, sortiert.</summary>
        internal List<string> ActiveContent(ContentDocument content) =>
            content.Mods.Where(entry => entry.Enabled && entry.Source != ContentSource.AxoClient)
                .Concat(content.Shaderpacks.Where(entry => entry.Enabled))
                .Select(entry => entry.Name)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();

        /// <summary>Fingerabdruck der aktiven Mods und Shader: ändert sich bei jedem Hinzufügen, Entfernen oder Update.</summary>
        internal string Fingerprint(ContentDocument content)
        {
            var parts = content.Mods.Where(entry => entry.Enabled && entry.Source != ContentSource.AxoClient)
                .Concat(content.Shaderpacks.Where(entry => entry.Enabled))
                .Select(entry => entry.Hashes.Sha1 ?? entry.File)
                .Order(StringComparer.Ordinal);
            return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))))[..16].ToLowerInvariant();
        }

        internal int Percentile(int[] values, int percent)
        {
            if (values.Length == 0)
            {
                return 0;
            }

            var sorted = values.Order().ToArray();
            return sorted[Math.Clamp((int)Math.Floor(sorted.Length * percent / 100.0), 0, sorted.Length - 1)];
        }
    }
}
