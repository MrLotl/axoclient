using System.Collections.Concurrent;
using System.Text;

namespace AxoClient.Common
{
    public class AppLog : IAppLog
    {
        private readonly ILogRedactor _logRedactor;
        private readonly BlockingCollection<string> _queue = new(new ConcurrentQueue<string>(), 10_000);
        private string? _dir;
        private Thread? _writer;

        public AppLog(ILogRedactor logRedactor)
        {
            _logRedactor = logRedactor;
        }

        public Task Initialize(string logsDirectory)
        {
            if (_writer != null)
            {
                return Task.CompletedTask;
            }

            _dir = logsDirectory;
            Directory.CreateDirectory(logsDirectory);
            _writer = new Thread(writeLoop) { IsBackground = true, Name = "AppLog" };
            _writer.Start();
            return Task.CompletedTask;
        }

        public Task Info(string message)
        {
            write("INFO", message, null);
            return Task.CompletedTask;
        }

        public void Warn(string message, Exception? exception = null) => write("WARN", message, exception);
        public void Error(string message, Exception? exception = null) => write("ERROR", message, exception);

        public string? CurrentFile => _dir == null ? null : Path.Combine(_dir, $"launcher-{DateTime.Now:yyyy-MM-dd}.log");

        private void write(string level, string message, Exception? exception)
        {
            var line = new StringBuilder()
                .Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(' ').Append(level).Append(' ')
                .Append(message);
            if (exception != null)
            {
                line.AppendLine().Append(exception);
            }

            var text = _logRedactor.Redact(line.ToString());
            System.Diagnostics.Debug.WriteLine(text);
            if (_dir != null)
            {
                _queue.TryAdd(text);
            }
        }

        private void writeLoop()
        {
            foreach (var line in _queue.GetConsumingEnumerable())
            {
                try
                {
                    File.AppendAllText(CurrentFile!, line + Environment.NewLine);
                }
                catch (IOException)
                {
                }
            }
        }

        public Task Prune(int days = 14)
        {
            if (_dir == null || !Directory.Exists(_dir))
            {
                return Task.CompletedTask;
            }

            foreach (var file in Directory.EnumerateFiles(_dir, "launcher-*.log"))
            {
                try
                {
                    if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-days))
                    {
                        File.Delete(file);
                    }
                }
                catch (IOException)
                {
                }
            }

            return Task.CompletedTask;
        }
    }
}
