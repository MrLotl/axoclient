using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IInstanceRecipes
    {
        Task<InstanceRecipe> Build(string instanceId, bool includeServers, bool includeOptions, bool includeModLock, CancellationToken cancellationToken);

        Task<string> Create(InstanceRecipe recipe, JobContext job);

        Task Apply(string instanceId, InstanceRecipe recipe, IReadOnlyCollection<string> previousItems, JobContext job);

        Task<IReadOnlyList<string>> ItemKeys(InstanceRecipe recipe);

        Task<string> Serialize(InstanceRecipe recipe);

        Task<InstanceRecipe> Parse(string json);

        Task<ContentType> ParseType(string type);

        Task<string> RequireSource(string source);
    }
}
