using System.Diagnostics;

namespace AxoClient.Common
{
    public sealed class RunningProcess : IAsyncDisposable
    {
        private readonly ILogRedactor _logRedactor;
        private const int MaxLines = 20_000;

        private readonly Process _process;
        private readonly LinkedList<LogLine> _lines = new();
        private readonly Lock _lock = new();
        private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private long _seq;

        internal RunningProcess(string key, Process process, ILogRedactor logRedactor)
        {
            _logRedactor = logRedactor;
            Key = key;
            _process = process;
            StartedAt = DateTimeOffset.Now;
        }

        public string Key { get; }
        public int Pid => _process.Id;
        public DateTimeOffset StartedAt { get; }
        public bool StopRequested { get; private set; }
        public bool HasExited => _exit.Task.IsCompleted;
        public Task<int> Exited => _exit.Task;

        public event Action<LogLine>? LineReceived;

        // Zeilen, für die das true liefert, erscheinen nirgends. So bleiben Antworten auf eigene Abfragen aus der Konsole.
        public Func<string, bool>? Hide { get; set; }

        public Task<IReadOnlyList<LogLine>> Lines(int max = MaxLines)
        {
            lock (_lock)
            {
                return Task.FromResult<IReadOnlyList<LogLine>>(_lines.Skip(Math.Max(0, _lines.Count - max)).ToList());
            }
        }

        public Task<string> Tail(int count = 400)
        {
            lock (_lock)
            {
                return Task.FromResult(string.Join('\n', _lines.Skip(Math.Max(0, _lines.Count - count)).Select(line => line.Text)));
            }
        }

        internal Task Start()
        {
            _process.OutputDataReceived += (value, dataReceivedEventArgs) => _ = add(dataReceivedEventArgs.Data, false);
            _process.ErrorDataReceived += (value, dataReceivedEventArgs) => _ = add(dataReceivedEventArgs.Data, true);
            _process.EnableRaisingEvents = true;
            _process.Exited += (_, _) =>
            {
                int code;
                try
                {
                    code = _process.ExitCode;
                }
                catch (InvalidOperationException)
                {
                    code = -1;
                }
                _exit.TrySetResult(code);
            };
            _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
            return Task.CompletedTask;
        }

        public async Task WriteLine(string line)
        {
            if (HasExited)
            {
                return;
            }

            await _process.StandardInput.WriteLineAsync(line);
            await _process.StandardInput.FlushAsync();
        }

        public async Task Stop(string? gracefulCommand = null, TimeSpan? grace = null)
        {
            if (HasExited)
            {
                return;
            }

            StopRequested = true;
            if (gracefulCommand != null)
            {
                try
                {
                    await WriteLine(gracefulCommand);
                    await Exited.WaitAsync(grace ?? TimeSpan.FromSeconds(30));
                    return;
                }
                catch (Exception exception) when (exception is TimeoutException or IOException or InvalidOperationException)
                {
                }
            }
            try
            {
                _process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }
        }

        private async Task add(string? text, bool stdErr)
        {
            if (text == null)
            {
                return;
            }

            if (Hide?.Invoke(text) == true)
            {
                return;
            }

            text = _logRedactor.Redact(text);
            var line = new LogLine(Interlocked.Increment(ref _seq), DateTimeOffset.Now, await DetectLevel(text, stdErr),
                await detectThread(text), text, stdErr);
            lock (_lock)
            {
                _lines.AddLast(line);
                if (_lines.Count > MaxLines)
                {
                    _lines.RemoveFirst();
                }
            }
            LineReceived?.Invoke(line);
        }

        internal Task<LogLevel> DetectLevel(string text, bool stdErr)
        {
            if (text.Contains("/ERROR]") || text.Contains("/FATAL]") || text.Contains(" ERROR ") || text.StartsWith("Exception")
                || text.StartsWith("\tat ") || text.StartsWith("Caused by:"))
            {
                return Task.FromResult(LogLevel.Error);
            }

            if (text.Contains("/WARN]") || text.Contains(" WARN "))
            {
                return Task.FromResult(LogLevel.Warn);
            }

            if (text.Contains("/DEBUG]"))
            {
                return Task.FromResult(LogLevel.Debug);
            }

            return Task.FromResult(stdErr ? LogLevel.Warn : LogLevel.Info);
        }

        private Task<string> detectThread(string text)
        {
            var open = text.IndexOf("] [", StringComparison.Ordinal);
            if (open < 0)
            {
                return Task.FromResult("");
            }

            var slash = text.IndexOf('/', open + 3);
            return Task.FromResult(slash > open ? text[(open + 3)..slash] : "");
        }

        public ValueTask DisposeAsync()
        {
            _process.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
