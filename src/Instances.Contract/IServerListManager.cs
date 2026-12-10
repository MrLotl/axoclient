using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IServerListManager
    {
        Task<IReadOnlyList<ServerEntry>> List(string instanceId);

        Task<IReadOnlySet<string>> NormalizedAddresses(string instanceId);

        byte[]? Icon(string instanceId, int index);

        Task Add(string instanceId, string name, string address, int? atIndex = null);

        Task Edit(string instanceId, int index, string name, string address);

        Task Remove(string instanceId, int index);

        Task Move(string instanceId, int from, int to);

        Task Replace(string instanceId, IReadOnlyList<(string Name, string Address)> servers);
    }
}
