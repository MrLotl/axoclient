using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IDeviceManager
    {
        Task<IReadOnlyList<DeviceEntry>> List(CancellationToken cancellationToken);

        Task Remove(string id, CancellationToken cancellationToken);

        Task RemoveOthers(CancellationToken cancellationToken);
    }
}
