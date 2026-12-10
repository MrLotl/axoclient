using AxoClient.Common;
using AxoClient.DataModel.Servers;

namespace AxoClient.Servers.Contract
{
    public interface IServerImport
    {
        Task<ServerImportInfo> Inspect(string directory);

        Task<int> CopyInto(string from, string to, JobContext job);
    }
}
