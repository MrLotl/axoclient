using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AxoClient.Common
{
    public sealed class ProcessRunner : IProcessRunner
    {
        private readonly ILogRedactor _logRedactor;
        private readonly Dictionary<string, RunningProcess> _running = new();
        private readonly Lock _lock = new();

        public ProcessRunner(ILogRedactor logRedactor)
        {
            _logRedactor = logRedactor;
        }

        public event Action<RunningProcess>? Started;
        public event Action<RunningProcess, int>? Exited;

        public async Task<RunningProcess> Start(string key, ProcessStartInfo processStartInfo)
        {
            processStartInfo.UseShellExecute = false;
            processStartInfo.RedirectStandardOutput = true;
            processStartInfo.RedirectStandardError = true;
            processStartInfo.RedirectStandardInput = true;
            processStartInfo.CreateNoWindow = true;
            processStartInfo.StandardOutputEncoding = System.Text.Encoding.UTF8;
            processStartInfo.StandardErrorEncoding = System.Text.Encoding.UTF8;

            // Kindprozesse erben "Strg+C ignorieren". Ein zurückgelassener Server ließe sich dann nicht mehr sauber beenden.
            if (OperatingSystem.IsWindows())
            {
                SetConsoleCtrlHandler(IntPtr.Zero, false);
            }

            var running = new RunningProcess(key, new Process { StartInfo = processStartInfo }, _logRedactor);
            await running.Start();
            lock (_lock)
            {
                _running[key] = running;
            }

            Started?.Invoke(running);
            _ = watch(running);
            return running;
        }

        public Task<RunningProcess?> Get(string key)
        {
            lock (_lock)
            {
                return Task.FromResult(_running.TryGetValue(key, out var value) && !value.HasExited ? value : null);
            }
        }

        public Task<RunningProcess?> GetIncludingExited(string key)
        {
            lock (_lock)
            {
                return Task.FromResult(_running.GetValueOrDefault(key));
            }
        }

        public IReadOnlyList<RunningProcess> All
        {
            get
            {
                lock (_lock)
                {
                    return _running.Values.ToList();
                }
            }
        }

        public bool AnyRunning(Func<string, bool>? filter = null)
        {
            lock (_lock)
            {
                return _running.Values.Any(value => !value.HasExited && (filter == null || filter(value.Key)));
            }
        }

        [DllImport("kernel32.dll")]
        private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);

        private async Task watch(RunningProcess running)
        {
            var code = await running.Exited;
            Exited?.Invoke(running, code);
        }
    }
}
