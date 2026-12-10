using AxoClient.DataModel.Game;
using CmlLib.Core;

namespace AxoClient.Game.Contract
{
    public interface ILoaderInstaller
    {
        LoaderType Type { get; }

        Task<IReadOnlyList<LoaderVersionInfo>> ListVersions(string minecraftVersion, CancellationToken cancellationToken);

        Task<string> Install(LoaderInstallContext context);

        Task<bool> IsInstalled(MinecraftPath path, string minecraftVersion, string? loaderVersion);
    }
}
