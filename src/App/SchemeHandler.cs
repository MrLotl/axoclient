using System.Reflection;
using AxoClient.Common;
using AxoClient.Game.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Servers.Contract;
using AxoClient.Skins.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.App
{
    public sealed class SchemeHandler
    {
        private readonly IImageFormats _imageFormats;
        private readonly IInstanceManager _instances;
        private readonly IWorldManager _worlds;
        private readonly IScreenshotManager _screenshots;
        private readonly IServerListManager _serverLists;
        private readonly ILocalServerManager _localServers;
        private readonly ISkinManager _skins;
        private readonly ICapeManager _capes;
        private readonly IAxoCapeManager _axoCapes;
        private readonly IPanoramaManager _panoramas;
        private readonly IRemoteHosts _remoteHosts;
        private readonly Assembly _assembly = typeof(SchemeHandler).Assembly;

        private readonly Dictionary<string, string> _mime = new(StringComparer.OrdinalIgnoreCase)
        {
            [".html"] = "text/html; charset=utf-8",
            [".js"] = "text/javascript; charset=utf-8",
            [".css"] = "text/css; charset=utf-8",
            [".json"] = "application/json",
            [".svg"] = "image/svg+xml",
            [".png"] = "image/png",
            [".jpg"] = "image/jpeg",
            [".woff2"] = "font/woff2",
            [".ttf"] = "font/ttf",
            [".ico"] = "image/x-icon"
        };

        public SchemeHandler(IImageFormats imageFormats, IInstanceManager instances, IWorldManager worlds, IScreenshotManager screenshots,
            IServerListManager serverLists, ILocalServerManager localServers, ISkinManager skins, ICapeManager capes, IAxoCapeManager axoCapes,
            IPanoramaManager panoramas, IRemoteHosts remoteHosts)
        {
            _imageFormats = imageFormats;
            _instances = instances;
            _worlds = worlds;
            _screenshots = screenshots;
            _serverLists = serverLists;
            _localServers = localServers;
            _skins = skins;
            _capes = capes;
            _axoCapes = axoCapes;
            _panoramas = panoramas;
            _remoteHosts = remoteHosts;
        }

        public Task<Stream?> App(string url, out string contentType)
        {
            var path = new Uri(url).AbsolutePath.TrimStart('/');
            if (path.StartsWith("axo/", StringComparison.Ordinal))
            {
                return Task.FromResult(Axo(url, out contentType));
            }

            if (path.Length == 0 || !path.Contains('.'))
            {
                path = "index.html";
            }

            var stream = _assembly.GetManifestResourceStream("wwwroot/" + path);
            if (stream == null && !path.StartsWith("assets/"))
            {
                stream = _assembly.GetManifestResourceStream("wwwroot/index.html");
            }

            contentType = _mime.GetValueOrDefault(Path.GetExtension(path), "application/octet-stream");
            if (stream == null)
            {
                contentType = "text/plain";
                return Task.FromResult<Stream?>(new MemoryStream("UI fehlt. Bitte mit 'npm run build' im Ordner ui bauen."u8.ToArray()));
            }
            return Task.FromResult<Stream?>(stream);
        }

        public Stream? Axo(string url, out string contentType)
        {
            contentType = "image/png";
            try
            {
                var uri = new Uri(url);
                var segments = uri.AbsolutePath.Trim('/').Split('/').Select(Uri.UnescapeDataString).ToArray();
                if (segments.Length < 2 || segments[0] != "axo")
                {
                    throw new UriFormatException();
                }

                var kind = segments[1];
                var parts = segments[2..];
                byte[]? bytes = kind switch
                {
                    "instance-icon" when parts.Length == 1 => readFile(_instances.ImagePath(parts[0], banner: false)),
                    "instance-banner" when parts.Length == 1 => readFile(_instances.ImagePath(parts[0], banner: true)),
                    "world-icon" when parts.Length == 2 => readFile(_worlds.IconPath(parts[0], parts[1])),
                    "screenshot" when parts.Length == 2 => readFile(_screenshots.PathOf(parts[0], parts[1])),
                    "server-icon" when parts.Length == 2 && int.TryParse(parts[1], out var index) => _serverLists.Icon(parts[0], index),
                    "server-icon-local" or "server-banner-local" when parts.Length == 1 && parts[0].Contains('.') =>
                        runSync(() => _remoteHosts.Image(parts[0], kind == "server-banner-local", uri.Query)),
                    "server-icon-local" when parts.Length == 1 => readFile(_localServers.IconPath(parts[0])),
                    "server-banner-local" when parts.Length == 1 => readFile(_localServers.BannerPath(parts[0])),
                    "skin-file" when parts.Length == 1 => readFile(_skins.FilePath(parts[0])),
                    "cape-file" when parts.Length == 1 => readFile(_capes.FilePath(parts[0])),
                    "official-cape" when parts.Length == 1 => runSync(() => _axoCapes.OfficialImage(parts[0], CancellationToken.None)),
                    "cape-submission" when parts.Length == 1 => runSync(() => _axoCapes.SubmissionImage(parts[0], CancellationToken.None)),
                    "panorama" when parts.Length == 1 => _panoramas.Get(parts[0]) ?? runSync(() => _panoramas.Fetch(parts[0])),
                    "panorama" when parts.Length == 2 && int.TryParse(parts[1], out var face) && face is >= 0 and <= 3 =>
                        _panoramas.Get(parts[0], face) ?? runSync(() => _panoramas.Fetch(parts[0], face)),
                    "head" when parts.Length == 1 => runSync(() => _skins.PlayerSkin(parts[0], CancellationToken.None)),
                    _ => null
                };
                if (bytes == null)
                {
                    contentType = "text/plain";
                    return new MemoryStream();
                }
                contentType = _imageFormats.MimeOf(bytes);
                return new MemoryStream(bytes);
            }
            catch (Exception exception) when (exception is UriFormatException or IOException or AxoException or UnauthorizedAccessException or TimeoutException)
            {
                contentType = "text/plain";
                return new MemoryStream();
            }
        }

        private byte[]? readFile(string? path) => path != null && File.Exists(path) ? File.ReadAllBytes(path) : null;

        private T? runSync<T>(Func<Task<T?>> work)
        {
#pragma warning disable VSTHRD002
            return Task.Run(work).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        }
    }
}
