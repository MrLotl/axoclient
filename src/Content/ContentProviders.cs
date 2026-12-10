using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;

namespace AxoClient.Content
{
    public sealed class ContentProviders : IContentProviders
    {
        private readonly Dictionary<string, IContentProvider> _byName;

        public ContentProviders(IEnumerable<IContentProvider> providers)
        {
            _byName = providers.ToDictionary(provider => provider.Source);
        }

        public IReadOnlyCollection<IContentProvider> All => _byName.Values;

        public Task<IContentProvider> Get(string source) =>
            Task.FromResult(_byName.TryGetValue(source, out var value) && value.IsAvailable
                ? value
                : throw new AxoException("content.sourceUnavailable", new() { ["source"] = source }));

        public async Task<IContentProvider> Get(ContentSource source) => await Get(source == ContentSource.CurseForge ? "curseforge" : "modrinth");

        public Task<bool> IsAvailable(string source) => Task.FromResult(_byName.TryGetValue(source, out var value) && value.IsAvailable);
    }
}
