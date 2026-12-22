namespace AxoClient.Instances.Contract
{
    public interface IImageFormats
    {
        bool IsPng(ReadOnlySpan<byte> data);

        bool IsJpeg(ReadOnlySpan<byte> data);

        bool IsPngOrJpeg(ReadOnlySpan<byte> data);

        (int Width, int Height)? PngSize(ReadOnlySpan<byte> data);

        string MimeOf(ReadOnlySpan<byte> data);

        int MaxImageBytes { get; }
    }
}
