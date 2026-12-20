using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AxoClient.Servers
{
    public sealed class ServerLeftovers : IServerLeftovers
    {
        private const int CommandLineInformation = 60;
        private const uint QueryLimitedInformation = 0x1000;
        private const uint CtrlC = 0;
        private const int Terminate = 15;
        private const uint ParentProcess = 0xFFFFFFFF;
        private static readonly SemaphoreSlim _console = new(1, 1);

        // Jeder Server wird mit dem vollen Pfad seiner JAR gestartet, daran ist er auch ohne gemerkte Prozess-ID zu erkennen.
        public Task<IReadOnlyList<int>> Find(string serverDirectory) => Task.Run<IReadOnlyList<int>>(() =>
        {
            var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(serverDirectory)) + Path.DirectorySeparatorChar;
            var found = new List<int>();
            foreach (var process in Process.GetProcessesByName("java").Concat(Process.GetProcessesByName("javaw")))
            {
                using (process)
                {
                    if (commandLine(process.Id).Contains(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        found.Add(process.Id);
                    }
                }
            }
            return found;
        });

        public async Task Stop(IReadOnlyList<int> processIds, TimeSpan grace, CancellationToken cancellationToken = default)
        {
            foreach (var processId in processIds)
            {
                using var process = open(processId);
                if (process == null)
                {
                    continue;
                }

                // Die Eingabe des Servers ist mit dem alten AxoClient verloren, "stop" geht nicht mehr. Strg+C speichert die Welt genauso.
                if (OperatingSystem.IsWindows())
                {
                    await interrupt(processId);
                }
                else
                {
                    kill(processId, Terminate);
                }

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(grace);
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(cancellationToken);
                }
            }
        }

        public Task<bool> IsWorldLocked(string dataDirectory)
        {
            if (OperatingSystem.IsMacOS() || !Directory.Exists(dataDirectory))
            {
                return Task.FromResult(false);
            }

            foreach (var file in Directory.EnumerateDirectories(dataDirectory).Select(world => Path.Combine(world, "session.lock")).Where(File.Exists))
            {
                try
                {
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
                    stream.Lock(0, 1);
                    stream.Unlock(0, 1);
                }
                catch (IOException)
                {
                    return Task.FromResult(true);
                }
            }
            return Task.FromResult(false);
        }

        private static Process? open(int processId)
        {
            try
            {
                return Process.GetProcessById(processId);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static async Task interrupt(int processId)
        {
            await _console.WaitAsync();
            try
            {
                FreeConsole();
                if (!AttachConsole((uint)processId))
                {
                    return;
                }

                // Das Signal geht an alle an dieser Konsole, also auch an AxoClient selbst. Kurz überhören, bis es angekommen ist.
                SetConsoleCtrlHandler(IntPtr.Zero, true);
                GenerateConsoleCtrlEvent(CtrlC, 0);
                await Task.Delay(300);
                FreeConsole();
                SetConsoleCtrlHandler(IntPtr.Zero, false);
            }
            finally
            {
                AttachConsole(ParentProcess);
                _console.Release();
            }
        }

        private static string commandLine(int processId)
        {
            if (!OperatingSystem.IsWindows())
            {
                try
                {
                    return File.ReadAllText($"/proc/{processId}/cmdline").Replace('\0', ' ');
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    return "";
                }
            }

            var handle = OpenProcess(QueryLimitedInformation, false, processId);
            if (handle == IntPtr.Zero)
            {
                return "";
            }

            var buffer = IntPtr.Zero;
            try
            {
                NtQueryInformationProcess(handle, CommandLineInformation, IntPtr.Zero, 0, out var size);
                if (size <= 0)
                {
                    return "";
                }

                buffer = Marshal.AllocHGlobal(size);
                if (NtQueryInformationProcess(handle, CommandLineInformation, buffer, size, out _) != 0)
                {
                    return "";
                }

                var text = Marshal.PtrToStructure<UnicodeString>(buffer);
                return Marshal.PtrToStringUni(text.Buffer, text.Length / 2);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
                CloseHandle(handle);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct UnicodeString
        {
            public ushort Length;
            public ushort MaximumLength;
            public IntPtr Buffer;
        }

        [DllImport("libc")]
        private static extern int kill(int processId, int signal);

        [DllImport("ntdll.dll")]
        private static extern int NtQueryInformationProcess(IntPtr process, int type, IntPtr buffer, int size, out int needed);

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll")]
        private static extern bool FreeConsole();

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(uint processId);

        [DllImport("kernel32.dll")]
        private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);

        [DllImport("kernel32.dll")]
        private static extern bool GenerateConsoleCtrlEvent(uint type, uint processGroup);
    }
}
