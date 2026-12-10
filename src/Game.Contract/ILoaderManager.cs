using AxoClient.DataModel.Game;

namespace AxoClient.Game.Contract
{
    public interface ILoaderManager
    {
        Task<ILoaderInstaller?> For(LoaderType type);

        Task<IReadOnlyList<LoaderVersionInfo>> ListVersions(LoaderType type, string minecraftVersion, CancellationToken cancellationToken);

        Task<string?> ResolveVersion(LoaderType type, string minecraftVersion, string? wanted, CancellationToken cancellationToken);
    }
}
