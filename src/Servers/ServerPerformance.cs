using System.Collections.Concurrent;
using System.Diagnostics;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Servers.Contract;

namespace AxoClient.Servers
{
    public sealed class ServerPerformance : IServerPerformance
    {
        private const int MaxSamples = 360;
        private static readonly TimeSpan _interval = TimeSpan.FromSeconds(10);

        private readonly IAppLog _appLog;
        private readonly ConcurrentDictionary<string, List<ServerSample>> _history = new();

        public ServerPerformance(IAppLog appLog)
        {
            _appLog = appLog;
        }

        public IReadOnlyList<ServerSample> History(string id)
        {
            if (!_history.TryGetValue(id, out var samples))
            {
                return [];
            }

            lock (samples)
            {
                return samples.ToList();
            }
        }

        public void Watch(LocalServer server, RunningProcess running, Func<int> players)
        {
            var probe = new TpsProbe(server.Software);
            var samples = new List<ServerSample>();
            _history[server.Id] = samples;
            running.Hide = probe.Answers;
            running.LineReceived += line => probe.Notice(line.Text);
            _ = measure(server, running, players, probe, samples);
        }

        private async Task measure(LocalServer server, RunningProcess running, Func<int> players, TpsProbe probe, List<ServerSample> samples)
        {
            try
            {
                for (var round = 0; !running.HasExited; round++)
                {
                    var online = players();
                    // Ohne Spieler pausieren neue Server ihre Welt. Gefragt wird nur jede halbe Minute, das hält die Logdatei klein.
                    if (online == 0)
                    {
                        probe.Reset();
                    }
                    else if (round % 3 == 0 && !running.StopRequested && probe.Ask() is { } command)
                    {
                        await running.WriteLine(command);
                    }

                    if (memoryOf(running.Pid) is { } memory)
                    {
                        var sample = new ServerSample(DateTimeOffset.Now, memory, online, online == 0 ? null : probe.Tps, probe.TakeLag());
                        lock (samples)
                        {
                            samples.Add(sample);
                            if (samples.Count > MaxSamples)
                            {
                                samples.RemoveAt(0);
                            }
                        }
                    }

                    await Task.WhenAny(running.Exited, Task.Delay(_interval));
                }
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                _appLog.Warn($"Leistung von Server \"{server.Id}\" nicht messbar", exception);
            }
        }

        private static long? memoryOf(int pid)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                return process.WorkingSet64 / 1024 / 1024;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                return null;
            }
        }
    }
}
