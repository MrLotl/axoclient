using AxoClient.Common;
using AxoClient.DataModel.Servers;

namespace AxoClient.Servers.Contract
{
    public interface ILocalServerManager
    {
        Task<string> ProcessKey(string id);

        Task<IServerSoftware> Software(ServerSoftware type);

        Task<IReadOnlyList<ServerVersionInfo>> Versions(ServerSoftware type, CancellationToken cancellationToken);

        Task<IReadOnlyList<ServerView>> List(CancellationToken cancellationToken = default);

        Task<LocalServer> Get(string id, CancellationToken cancellationToken = default);

        string? IconPath(string id);

        string? BannerPath(string id);

        Task SetImage(string id, bool banner, byte[]? data, CancellationToken cancellationToken = default);

        Task SetBackdrop(string id, bool gradientOnly, int panoramaView, CancellationToken cancellationToken = default);

        Task<LocalServer> Create(ServerRequest request, CancellationToken cancellationToken = default);

        Task<LocalServer> Import(ServerRequest request, string folder, JobContext job);

        Task<LocalServer> Update(string id, ServerRequest request, CancellationToken cancellationToken = default);

        Task<int> NextFreePort(CancellationToken cancellationToken = default);

        Task Delete(string id, CancellationToken cancellationToken = default);

        // Auch wahr, wenn der Server noch aus einer früheren Sitzung läuft.
        Task<bool> IsRunning(string id);

        Task Start(string id);

        Task Stop(string id);

        Task StopAll();

        Task SendCommand(string id, string command);

        Task<IReadOnlyList<LogLine>> LogOf(string id, int max = 5000);

        Task RunCrashAction(string id, string action, string? file);

        bool AnyRunning { get; }
    }
}
