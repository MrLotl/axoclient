namespace AxoClient.Common
{
    public interface IDownloadManager
    {
        Task DownloadAll(IReadOnlyCollection<DownloadRequest> requests, IProgress<double>? progress,
        CancellationToken cancellationToken);

        Task Download(DownloadRequest request, IProgress<double>? progress, CancellationToken cancellationToken);

        Task<bool> HashMatches(string path, DownloadRequest request);
    }
}
