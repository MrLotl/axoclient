using AxoClient.Common;
using AxoClient.DataModel.Game;
using CmlLib.Core;

namespace AxoClient.Game.Contract
{
    public interface IMinecraftInstaller
    {
        Task<MinecraftPath> PathFor(string gameDirectory);

        Task<MinecraftLauncher> CreateLauncher(MinecraftPath path);

        Task<string?> InstalledVersionName(string minecraftVersion, LoaderType loader, string? loaderVersion);

        Task<bool> IsVersionPresent(string versionName);

        Task<string> Install(MinecraftPath path, string minecraftVersion, LoaderType loader, string? loaderVersion, JobContext job);
    }
}
