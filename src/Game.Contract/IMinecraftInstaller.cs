using AxoClient.Common;
using AxoClient.DataModel.Game;
using CmlLib.Core;

namespace AxoClient.Game.Contract
{
    public interface IMinecraftInstaller
    {
        MinecraftPath PathFor(string gameDirectory);

        MinecraftLauncher CreateLauncher(MinecraftPath path);

        string? InstalledVersionName(string minecraftVersion, LoaderType loader, string? loaderVersion);

        bool IsVersionPresent(string versionName);

        Task<string> Install(MinecraftPath path, string minecraftVersion, LoaderType loader, string? loaderVersion, JobContext job);
    }
}
