using AxoClient.Common;

namespace AxoClient.DataModel.Skins
{
    public interface ILibraryDocument<TItem> : IVersionedDocument
    {
        List<TItem> Items { get; }
    }
}
