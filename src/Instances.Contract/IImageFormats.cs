namespace AxoClient.Instances.Contract
{
    public interface IImageFormats
    {
        bool IsPng(ReadOnlySpan<byte> data);

        bool IsJpeg(ReadOnlySpan<byte> data);

        Task<bool> IsPngOrJpeg(ReadOnlySpan<byte> data);

        Task<(int Width, int Height)?> PngSize(ReadOnlySpan<byte> data);

        string MimeOf(ReadOnlySpan<byte> data);

        int MaxImageBytes { get; }
    }
}
