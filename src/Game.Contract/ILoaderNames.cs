using AxoClient.DataModel.Game;

namespace AxoClient.Game.Contract
{
    public interface ILoaderNames
    {
        string Display(LoaderType type);

        string ModrinthId(LoaderType type);

        bool SupportsMods(LoaderType type);
    }
}
