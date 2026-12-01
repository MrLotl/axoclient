using AxoClient.Accounts.Contract;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>Beim Dienst angemeldete Geräte ansehen und abmelden.</summary>
    public sealed class DeviceManager : IDeviceManager
    {
        private readonly IOnlineClient _client;
        private readonly IUuidHelper _uuidHelper;

        public DeviceManager(IOnlineClient client, IUuidHelper uuidHelper)
        {
            _client = client;
            _uuidHelper = uuidHelper;
        }

        public async Task<IReadOnlyList<DeviceEntry>> List(CancellationToken cancellationToken) =>
            (await _client.Send<DevicesResponse>(HttpMethod.Get, "/devices", cancellationToken: cancellationToken))?.Devices ?? [];

        public Task Remove(string id, CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Delete, $"/devices/{_uuidHelper.RequireUuid(id)}", cancellationToken: cancellationToken);

        public Task RemoveOthers(CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Delete, "/devices", cancellationToken: cancellationToken);
    }
}
