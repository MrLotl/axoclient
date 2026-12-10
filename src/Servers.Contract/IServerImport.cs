using AxoClient.Common;
using AxoClient.DataModel.Servers;

namespace AxoClient.Servers.Contract
{
    public interface IServerImport
    {
        ServerImportInfo Inspect(string directory);

        int CopyInto(string from, string to, JobContext job);
    }
}
