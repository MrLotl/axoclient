using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;

namespace AxoClient.Content.Contract
{
    public interface IModCompatibility
    {
        Task<bool> LoaderFits(List<string> modLoaders, LoaderType loader, string minecraftVersion);

        Task<bool> ModFits(ModMetadata meta, LoaderType loader, string minecraftVersion);
    }
}
