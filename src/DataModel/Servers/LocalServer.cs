using AxoClient.Common;

namespace AxoClient.DataModel.Servers
{
    public sealed class LocalServer : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public ServerSoftware Software { get; set; } = ServerSoftware.Paper;
        public string Version { get; set; } = "";
        public int Port { get; set; } = 25565;
        public int MaxPlayers { get; set; } = 10;
        public int MemoryMb { get; set; } = 4096;
        public bool OpenToInternet { get; set; }
        public bool EulaAccepted { get; set; }
        public bool GradientOnly { get; set; }
        public int PanoramaView { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        public string? InstalledJar { get; set; }
        public string? InstalledFor { get; set; }
    }
}
