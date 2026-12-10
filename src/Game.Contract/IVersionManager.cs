using AxoClient.DataModel.Game;

namespace AxoClient.Game.Contract
{
    public interface IVersionManager
    {
        Task<IReadOnlyList<GameVersionInfo>> List(CancellationToken cancellationToken = default);

        Task<string> LatestRelease(CancellationToken cancellationToken = default);

        Task<string?> UrlOf(string version, CancellationToken cancellationToken = default);

        Task<VersionType?> TypeOf(string version, CancellationToken cancellationToken = default);
    }
}
