using AxoClient.DataModel.Game;

namespace AxoClient.DataModel.Import
{
    public sealed record ForeignImportChoice(string Id, string Name, LoaderType Loader, string MinecraftVersion, ForeignImportParts Parts);
}
