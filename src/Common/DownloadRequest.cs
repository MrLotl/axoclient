namespace AxoClient.Common
{
    public sealed record DownloadRequest(string Url, string TargetPath, string? Sha1 = null, string? Sha512 = null, long? Size = null,
        string? Sha256 = null)
    {
        public string? ExpectedHash => Sha512 ?? Sha256 ?? Sha1;
    }
}
