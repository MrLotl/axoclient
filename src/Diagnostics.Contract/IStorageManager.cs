using AxoClient.DataModel.Diagnostics;

namespace AxoClient.Diagnostics.Contract
{
    public interface IStorageManager
    {
        Task<StorageOverview> Scan(CancellationToken cancellationToken);

        long CleanBackups(int keepDays = 30);

        Task<long> CleanVersions(CancellationToken cancellationToken);

        long CleanJava();

        Task<long> CleanCache();

        Task<long> CleanLogs();

        Task<long> CleanGameLogs();
    }
}
