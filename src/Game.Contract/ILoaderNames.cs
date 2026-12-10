using AxoClient.DataModel.Game;

namespace AxoClient.Game.Contract
{
    public interface ILoaderNames
    {
        Task<string> Display(LoaderType type);

        Task<string> ModrinthId(LoaderType type);

        Task<bool> SupportsMods(LoaderType type);
    }
}
