using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Game.Contract;

namespace AxoClient.Servers
{
    public abstract class PaperProjectServer : ServerSoftwareBase
    {
        private readonly IApiClient _api;
        private readonly string _project;
        private const string Fill = "https://fill.papermc.io/v3/projects/";

        protected PaperProjectServer(IApiClient api, string project, IGameVersionHelper gameVersionHelper)
            : base(gameVersionHelper)
        {
            _api = api;
            _project = project;
        }

        public override async Task<IReadOnlyList<ServerVersionInfo>> ListVersions(CancellationToken cancellationToken)
        {
            using var json = JsonDocument.Parse(await _api.GetString(Fill + _project, TimeSpan.FromHours(1), cancellationToken));
            var versions = json.RootElement.GetProperty("versions");
            var ids = versions.ValueKind == JsonValueKind.Object
                ? versions.EnumerateObject().SelectMany(property => property.Value.EnumerateArray().Select(versionElement => versionElement.GetString()!)).ToList()
                : versions.EnumerateArray().Select(version => version.GetString()!).Reverse().ToList();
            return ids.Select(id => new ServerVersionInfo(id, Type == ServerSoftware.Velocity
                                                              || !(id.Contains("-pre", StringComparison.OrdinalIgnoreCase)
                                                                   || id.Contains("-rc", StringComparison.OrdinalIgnoreCase))))
                .ToList();
        }

        public override async Task<int> RequiredJava(string version)
        {
            var fallback = await FallbackJava(version);
            try
            {
                using var info = JsonDocument.Parse(await _api.GetString(
                    $"{Fill}{_project}/versions/{Uri.EscapeDataString(version)}", TimeSpan.FromHours(6)));
                if (info.RootElement.TryGetProperty("version", out var versionElement)
                    && versionElement.TryGetProperty("java", out var java)
                    && java.TryGetProperty("version", out var javaVersion)
                    && javaVersion.TryGetProperty("minimum", out var minimum)
                    && minimum.TryGetInt32(out var major))
                {
                    return Math.Max(major, fallback);
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or AxoException
                                           or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                // API nicht erreichbar: geschätzte Version verwenden
            }
            return fallback;
        }

        protected virtual Task<int> FallbackJava(string version) => base.RequiredJava(version);

        public override async Task<DownloadRequest> ResolveJar(string version, string targetPath, CancellationToken cancellationToken)
        {
            using var build = JsonDocument.Parse(await _api.GetString(
                $"{Fill}{_project}/versions/{Uri.EscapeDataString(version)}/builds/latest", cancellationToken: cancellationToken));
            var downloads = build.RootElement.GetProperty("downloads");
            var server = downloads.TryGetProperty("server:default", out var main) ? main : downloads.EnumerateObject().First().Value;
            var checksums = server.TryGetProperty("checksums", out var checksumsElement) ? checksumsElement : default;
            return new DownloadRequest(server.GetProperty("url").GetString()!, targetPath,
                Sha256: checksums.ValueKind == JsonValueKind.Object && checksums.TryGetProperty("sha256", out var hash) ? hash.GetString() : null,
                Size: server.TryGetProperty("size", out var size) ? size.GetInt64() : null);
        }
    }
}
