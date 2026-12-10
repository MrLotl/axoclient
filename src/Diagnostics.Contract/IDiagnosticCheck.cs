using AxoClient.DataModel.Diagnostics;

namespace AxoClient.Diagnostics.Contract
{
    public interface IDiagnosticCheck
    {
        string Area { get; }
        Task<IReadOnlyList<DiagnosticItem>> Run(CancellationToken cancellationToken);
    }
}
