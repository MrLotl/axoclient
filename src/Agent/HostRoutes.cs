using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Remote;
using AxoClient.Remote.Requests;
using AxoClient.Servers.Contract;

namespace AxoClient.Agent
{
    // Nachrichten, die es nur für entfernte Rechner gibt: über den Rechner selbst, seine Ordner und die Kopplung.
    public sealed class HostRoutes
    {
        private const int MaxFolders = 1000;
        private readonly AppPaths _paths;
        private readonly ServerRoutes _serverRoutes;
        private readonly ILocalServerManager _servers;
        private readonly IJobManager _jobs;
        private readonly ISystemInfo _systemInfo;
        private readonly IAppInfo _appInfo;
        private readonly IPathGuard _pathGuard;
        private readonly Autostart _autostart;

        public HostRoutes(AppPaths paths, ServerRoutes serverRoutes, ILocalServerManager servers, IJobManager jobs, ISystemInfo systemInfo, IAppInfo appInfo,
            IPathGuard pathGuard, Autostart autostart)
        {
            _paths = paths;
            _serverRoutes = serverRoutes;
            _servers = servers;
            _jobs = jobs;
            _systemInfo = systemInfo;
            _appInfo = appInfo;
            _pathGuard = pathGuard;
            _autostart = autostart;
        }

        public string? PublicIp { get; set; }

        public Func<string, Task>? Unpair { get; set; }

        public void Register(MessageRouter router)
        {
            _serverRoutes.Register(router);
            router.On("console.sources", () => Task.FromResult<object?>(_serverRoutes.ConsoleSources()));
            router.On("localServers.list", async cancellationToken => await _servers.List(cancellationToken));
            router.On<ServerSaveData>("localServers.save", async (request, cancellationToken) =>
            {
                // Die Freigabe im Router ist für Server zu Hause. Hier steht der Rechner meist selbst im Internet.
                var server = new ServerRequest(request.Name, request.Software, request.Version, request.Port, request.MaxPlayers, request.MemoryMb,
                    OpenToInternet: false, request.EulaAccepted, placeOf(request.Folder));
                return request.Id == null ? await _servers.Create(server, cancellationToken) : await _servers.Update(request.Id, server, cancellationToken);
            });
            router.On<ServerImageRequest>("localServers.image", async (request, cancellationToken) =>
                (request.Banner ? _servers.BannerPath(request.Id) : _servers.IconPath(request.Id)) is { } path
                    ? Convert.ToBase64String(await File.ReadAllBytesAsync(path, cancellationToken))
                    : null);
            router.On<IdData>("jobs.cancel", async (request, _) => await _jobs.Cancel(request.Id));

            router.On("remote.info", () => Task.FromResult<object?>(new HostInfo(System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                _paths.Servers, _systemInfo.Memory().TotalMb, PublicIp, ServerNetwork.LanAddress(), _autostart.Enabled, _appInfo.Version)));
            router.On<HostFolderData>("remote.folders", (request, _) => Task.FromResult<object?>(folders(request.Path)));
            router.On<HostNewFolderData>("remote.createFolder", (request, _) =>
            {
                var path = _pathGuard.IsSafeFileName(request.Name) ? Path.Combine(absolute(request.Path), request.Name) : throw new AxoException("remote.folderName");
                return Task.FromResult<object?>(folders(Directory.CreateDirectory(path).FullName));
            });
            router.On<HostAutostartData>("remote.autostart", async (request, _) =>
            {
                await _autostart.Set(request.Enabled);
                return null;
            });
            router.On<IdData>("remote.unpair", async (request, _) =>
            {
                if (Unpair != null)
                {
                    await Unpair(request.Id);
                }

                return null;
            });
        }

        private string? placeOf(string? folder) =>
            string.IsNullOrWhiteSpace(folder) || absolute(folder) == _paths.Servers ? null : absolute(folder);

        private static string absolute(string path) =>
            Path.IsPathFullyQualified(path) && !path.Contains('\0')
                ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))
                : throw new AxoException("remote.folderInvalid");

        // Ohne Pfad geht es ganz oben los: "/" oder unter Windows die Laufwerke.
        private static HostFolders folders(string? path)
        {
            if (string.IsNullOrEmpty(path))
            {
                if (OperatingSystem.IsWindows())
                {
                    return new HostFolders("", null, DriveInfo.GetDrives().Select(drive => new HostFolder(drive.Name, drive.Name)).ToList());
                }

                path = "/";
            }

            var full = absolute(path);
            if (!Directory.Exists(full))
            {
                throw new AxoException("remote.folderMissing");
            }

            var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
            return new HostFolders(full, Path.GetDirectoryName(full) ?? (OperatingSystem.IsWindows() ? "" : null),
                Directory.EnumerateDirectories(full, "*", options).Order(StringComparer.OrdinalIgnoreCase).Take(MaxFolders)
                    .Select(directory => new HostFolder(Path.GetFileName(directory), directory)).ToList());
        }
    }
}
