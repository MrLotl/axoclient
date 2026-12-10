using AxoClient.Common;
using AxoClient.DataModel.Import;

namespace AxoClient.Import.Contract
{
    public interface IForeignScanner
    {
        bool IsModFile(string file);

        Task<ForeignInstance?> Get(string id);

        Task<IReadOnlyList<ForeignLauncherView>> Scan(JobContext job);

        Task<ForeignInstance> FromFolder(string root, string fallbackName);
    }
}
