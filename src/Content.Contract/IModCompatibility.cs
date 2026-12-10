using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;

namespace AxoClient.Content.Contract
{
    public interface IModCompatibility
    {
        bool LoaderFits(List<string> modLoaders, LoaderType loader, string minecraftVersion);

        bool ModFits(ModMetadata meta, LoaderType loader, string minecraftVersion);
    }
}
