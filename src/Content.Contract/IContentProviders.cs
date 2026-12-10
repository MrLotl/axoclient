using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    public interface IContentProviders
    {
        IReadOnlyCollection<IContentProvider> All { get; }

        Task<IContentProvider> Get(string source);

        Task<IContentProvider> Get(ContentSource source);

        Task<bool> IsAvailable(string source);
    }
}
