using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface ISharedInstanceManager
    {
        Task<IReadOnlyList<SharedPackView>> List(CancellationToken cancellationToken);

        Task<bool> HasChanges(string instanceId, CancellationToken cancellationToken);

        Task Publish(string instanceId, string? note, CancellationToken cancellationToken);

        Task Invite(string packId, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken);

        Task RemoveMember(string packId, string uuid, CancellationToken cancellationToken);

        Task Unshare(string packId, CancellationToken cancellationToken);

        Task<SharedPackContent> Content(string packId, CancellationToken cancellationToken);

        Task<string> Subscribe(string packId, CancellationToken cancellationToken);

        Task Update(string packId, CancellationToken cancellationToken);

        Task EnsureCurrent(string instanceId, CancellationToken cancellationToken);
    }
}
