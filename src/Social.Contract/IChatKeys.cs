using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IChatKeys
    {
        Task EnsureUploaded(CancellationToken cancellationToken);

        Task<IReadOnlyList<DeviceKey>> KeysOf(string uuid, bool refresh, CancellationToken cancellationToken);
    }
}
