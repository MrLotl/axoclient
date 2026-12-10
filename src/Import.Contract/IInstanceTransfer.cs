using AxoClient.Common;
using AxoClient.DataModel.Import;

namespace AxoClient.Import.Contract
{
    public interface IInstanceTransfer
    {
        Task<ForeignLauncherView> OwnSources(string exceptId, CancellationToken cancellationToken);

        Task<ForeignImportResult> Transfer(string sourceId, string targetId, ForeignImportParts parts, JobContext job);
    }
}
