using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    public interface IModScanner
    {
        Task<IReadOnlyList<ModScanFinding>> Scan(string path, string? sha1, CancellationToken cancellationToken);

        Task<IReadOnlyList<string>> SystemIndicators();
    }
}
