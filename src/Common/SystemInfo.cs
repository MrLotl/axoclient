using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AxoClient.Common
{
    public partial class SystemInfo : ISystemInfo
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [LibraryImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        public (long TotalMb, long FreeMb) Memory()
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (OperatingSystem.IsWindows() && GlobalMemoryStatusEx(ref status))
            {
                return ((long)(status.TotalPhys / 1024 / 1024), (long)(status.AvailPhys / 1024 / 1024));
            }

            if (OperatingSystem.IsLinux() && readMemInfo() is { } memory)
            {
                return memory;
            }

            var memoryInfo = GC.GetGCMemoryInfo();
            return (memoryInfo.TotalAvailableMemoryBytes / 1024 / 1024, memoryInfo.TotalAvailableMemoryBytes / 1024 / 1024 / 2);
        }

        private static (long TotalMb, long FreeMb)? readMemInfo()
        {
            try
            {
                var values = File.ReadLines("/proc/meminfo").Select(line => line.Split([':', ' '], StringSplitOptions.RemoveEmptyEntries))
                    .Where(parts => parts.Length >= 2).ToDictionary(parts => parts[0], parts => long.TryParse(parts[1], out var value) ? value / 1024 : 0);
                return (values["MemTotal"], values.GetValueOrDefault("MemAvailable"));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or KeyNotFoundException)
            {
                return null;
            }
        }

        public Task<long> FreeDiskBytes(string path)
        {
            try
            {
                var root = Path.GetPathRoot(Path.GetFullPath(path));
                return Task.FromResult(root == null ? long.MaxValue : new DriveInfo(root).AvailableFreeSpace);
            }
            catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
            {
                return Task.FromResult(long.MaxValue);
            }
        }

        public Task<int> RecommendedMemoryMb(int modCount, long totalMb)
        {
            var wanted = modCount switch
            {
                0 => 2048,
                < 30 => 4096,
                < 100 => 6144,
                < 200 => 8192,
                _ => 10240
            };
            var cap = (int)Math.Max(2048, totalMb / 2);
            return Task.FromResult(Math.Min(wanted, cap) / 512 * 512);
        }

        public Task<int> MinimumMemoryMb(int modCount) => Task.FromResult(modCount switch
        {
            0 => 1024,
            < 30 => 2048,
            < 100 => 3072,
            _ => 4096
        });

        public string WindowsVersion => Environment.OSVersion.VersionString;

        public Task<IReadOnlyList<(string Name, string Driver)>> GraphicsCards()
        {
            var cards = new List<(string Name, string Driver)>();
            if (!OperatingSystem.IsWindows())
            {
                return Task.FromResult<IReadOnlyList<(string Name, string Driver)>>(cards);
            }

            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEMCurrentControlSetControlClass{4d36e968-e325-11ce-bfc1-08002be10318}");
                if (key == null)
                {
                    return Task.FromResult<IReadOnlyList<(string Name, string Driver)>>(cards);
                }

                foreach (var sub in key.GetSubKeyNames().Where(subKeyName => subKeyName.All(char.IsDigit)))
                {
                    using var card = key.OpenSubKey(sub);
                    if (card?.GetValue("DriverDesc") is string name && card.GetValue("DriverVersion") is string version)
                    {
                        cards.Add((name, version));
                    }
                }
            }
            catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
            }

            return Task.FromResult<IReadOnlyList<(string Name, string Driver)>>(cards);
        }
    }
}
