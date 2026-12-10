using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IServerPing
    {
        Task<ServerStatus> Ping(string address, int timeoutMs = 4000, CancellationToken cancellationToken = default);

        Task<string> Normalize(string address);

        Task<(string Host, int Port)> ParseAddress(string address);

        Task<bool> IsValidAddress(string? address);
    }
}
