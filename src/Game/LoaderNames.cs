using AxoClient.DataModel.Game;
using AxoClient.Game.Contract;

namespace AxoClient.Game
{
    public class LoaderNames : ILoaderNames
    {
        public Task<string> Display(LoaderType type) => Task.FromResult(type switch
        {
            LoaderType.Vanilla => "Vanilla",
            LoaderType.Fabric => "Fabric",
            LoaderType.Forge => "Forge",
            LoaderType.NeoForge => "NeoForge",
            LoaderType.Quilt => "Quilt",
            _ => type.ToString()
        });

        public Task<string> ModrinthId(LoaderType type) => Task.FromResult(type switch
        {
            LoaderType.NeoForge => "neoforge",
            _ => type.ToString().ToLowerInvariant()
        });

        public Task<bool> SupportsMods(LoaderType type) => Task.FromResult(type != LoaderType.Vanilla);
    }
}
