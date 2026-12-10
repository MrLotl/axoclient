using AxoClient.Common;
using AxoClient.DataModel.Import;

namespace AxoClient.Import.Contract
{
    public interface IForeignScanner
    {
        bool IsModFile(string file);

        ForeignInstance? Get(string id);

        Task<IReadOnlyList<ForeignLauncherView>> Scan(JobContext job);

        ForeignInstance FromFolder(string root, string fallbackName);
    }
}
