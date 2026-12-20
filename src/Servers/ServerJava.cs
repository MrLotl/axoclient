using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.Game.Contract;
using AxoClient.Servers.Contract;

namespace AxoClient.Servers
{
    public sealed class ServerJava : IServerJava
    {
        private static readonly string _executable = OperatingSystem.IsWindows() ? "java.exe" : "java";
        private static readonly string _archive = OperatingSystem.IsWindows() ? ".zip" : ".tar.gz";
        private readonly AppPaths _paths;
        private readonly IApiClient _api;
        private readonly IDownloadManager _downloads;
        private readonly IJavaManager _java;
        private readonly IPathGuard _pathGuard;

        public ServerJava(AppPaths paths, IApiClient api, IDownloadManager downloads, IJavaManager java, IPathGuard pathGuard)
        {
            _paths = paths;
            _api = api;
            _downloads = downloads;
            _java = java;
            _pathGuard = pathGuard;
        }

        private Task<string> folder(int major) => Task.FromResult(Path.Combine(_paths.Java, $"server-jre-{major}"));

        public async Task<string> Ensure(int required, JobContext job)
        {
            var major = required == 16 ? 17 : required;
            if (await findOwn(major) is { } own)
            {
                return own;
            }

            foreach (var runtime in await _java.FindAll(job.Token))
            {
                if (major == 8 ? runtime.Major == 8 : runtime.Major >= major)
                {
                    var exePath = Path.Combine(Path.GetDirectoryName(runtime.Path)!, _executable);
                    if (File.Exists(exePath))
                    {
                        return exePath;
                    }
                }
            }

            await job.Status("servers.downloadingJava", ("major", major));
            var architecture = RuntimeInformation.OSArchitecture == Architecture.Arm64 && !OperatingSystem.IsWindows() ? "aarch64" : "x64";
            var system = OperatingSystem.IsWindows() ? "windows" : "linux";
            using var assets = JsonDocument.Parse(await _api.GetString(
                $"https://api.adoptium.net/v3/assets/latest/{major}/hotspot?architecture={architecture}&image_type=jre&os={system}&vendor=eclipse",
                TimeSpan.FromHours(6), job.Token));
            var package = assets.RootElement.EnumerateArray()
                .Select(asset => asset.GetProperty("binary").GetProperty("package"))
                .FirstOrDefault(packageElement => packageElement.GetProperty("name").GetString()!.EndsWith(_archive));
            if (package.ValueKind != JsonValueKind.Object)
            {
                throw new AxoException("servers.javaUnavailable", new() { ["major"] = major });
            }

            var zip = Path.Combine(_paths.Tmp, $"server-jre-{major}{_archive}");
            await _downloads.Download(new DownloadRequest(package.GetProperty("link").GetString()!, zip,
                Sha256: package.GetProperty("checksum").GetString(), Size: package.GetProperty("size").GetInt64()), await job.Range(0, 0.9), job.Token);
            try
            {
                var target = await folder(major);
                if (Directory.Exists(target))
                {
                    Directory.Delete(target, recursive: true);
                }

                await job.Status("servers.extractingJava");
                await Task.Run(() =>
                {
                    if (!OperatingSystem.IsWindows())
                    {
                        // Behält die Rechte, sonst wäre java nicht ausführbar.
                        Directory.CreateDirectory(target);
                        using var packed = new GZipStream(File.OpenRead(zip), CompressionMode.Decompress);
                        TarFile.ExtractToDirectory(packed, target, overwriteFiles: true);
                        return;
                    }

                    using var archive = ZipFile.OpenRead(zip);
                    foreach (var entry in archive.Entries)
                    {
                        var path = _pathGuard.SafeCombine(target, entry.FullName.TrimEnd('/'));
                        if (path == null)
                        {
                            continue;
                        }

                        if (entry.FullName.EndsWith('/'))
                        {
                            Directory.CreateDirectory(path);
                        }
                        else
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                            entry.ExtractToFile(path, overwrite: true);
                        }
                    }
                }, job.Token);
            }
            finally
            {
                File.Delete(zip);
            }
            return await findOwn(major) ?? throw new AxoException("servers.javaUnavailable", new() { ["major"] = major });
        }

        private async Task<string?> findOwn(int major)
        {
            var directory = await folder(major);
            return Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, _executable, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4 })
                    .FirstOrDefault()
                : null;
        }
    }
}
