using AxoClient.Common;
using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    public interface IModBundles
    {
        Task<IReadOnlyList<BundleModDefinition>> Catalog(string bundle);

        Task<ModBundlePreview> Preview(string instanceId, string bundle, CancellationToken cancellationToken = default);

        Task<ModBundleResult> Install(string instanceId, string bundle, IReadOnlyCollection<string> keys, JobContext job);
    }
}
