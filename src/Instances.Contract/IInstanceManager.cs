using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IInstanceManager
    {
        Task<JsonStore<Instance>> StoreOf(string id);

        Task<JsonStore<ContentDocument>> ContentOf(string id);

        Task<string> GameDirectory(string id);

        Task<string> ProcessKey(string id);

        Task<IReadOnlyList<string>> Ids();

        Task<IReadOnlyList<Instance>> LoadAll(CancellationToken cancellationToken = default);

        Task<Instance> Get(string id, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<InstanceSummary>> List(CancellationToken cancellationToken = default);

        Task<InstanceSummary> Summary(Instance instance, CancellationToken cancellationToken = default);

        Task<Instance> Create(CreateInstanceRequest request, OriginType origin = OriginType.Empty,
        CancellationToken cancellationToken = default);

        Task<Instance> Copy(string sourceId, string newName, JobContext job);

        Task<Instance> Update(string id, InstanceUpdate update, CancellationToken cancellationToken = default);

        Task Save(Instance instance, CancellationToken cancellationToken = default);

        Task Delete(string id, CancellationToken cancellationToken = default);

        Task SetBackdrop(string id, bool gradientOnly, int panoramaView, CancellationToken cancellationToken = default);

        Task SetImage(string id, bool banner, byte[]? data, CancellationToken cancellationToken = default);

        string? ImagePath(string id, bool banner);

        Task<bool> IsTransient(string relative);
    }
}
