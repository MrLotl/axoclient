using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IReleaseAdmin
    {
        Task<ReleaseState> State(CancellationToken cancellationToken);

        Task Publish(string version, string channel, CancellationToken cancellationToken);

        Task Promote(string version, CancellationToken cancellationToken);
    }
}
