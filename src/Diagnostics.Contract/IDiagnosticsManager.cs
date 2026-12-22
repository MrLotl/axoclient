using AxoClient.Common;
using AxoClient.DataModel.Diagnostics;

namespace AxoClient.Diagnostics.Contract
{
    public interface IDiagnosticsManager
    {
        Task<IReadOnlyList<DiagnosticItem>> Run(JobContext job);
    }
}
