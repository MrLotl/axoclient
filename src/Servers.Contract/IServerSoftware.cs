using AxoClient.Common;
using AxoClient.DataModel.Servers;

namespace AxoClient.Servers.Contract
{
    public interface IServerSoftware
    {
        ServerSoftware Type { get; }

        bool IsProxy { get; }

        Task<IReadOnlyList<ServerVersionInfo>> ListVersions(CancellationToken cancellationToken);

        Task<DownloadRequest> ResolveJar(string version, string targetPath, CancellationToken cancellationToken);

        Task<int> RequiredJava(string version);
    }
}
