using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>Beim Dienst angemeldete Geräte des aktiven Kontos.</summary>
    public interface IDeviceManager
    {
        Task<IReadOnlyList<DeviceEntry>> List(CancellationToken cancellationToken);

        Task Remove(string id, CancellationToken cancellationToken);

        Task RemoveOthers(CancellationToken cancellationToken);
    }
}
