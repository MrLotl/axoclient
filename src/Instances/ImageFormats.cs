using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
    public class ImageFormats : IImageFormats
    {
        public int MaxImageBytes => 5 * 1024 * 1024;

        public bool IsPng(ReadOnlySpan<byte> data) =>
            data.Length > 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });

        public bool IsJpeg(ReadOnlySpan<byte> data) => data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;

        public Task<bool> IsPngOrJpeg(ReadOnlySpan<byte> data) => Task.FromResult(IsPng(data) || IsJpeg(data));

        public Task<(int Width, int Height)?> PngSize(ReadOnlySpan<byte> data)
        {
            if (!IsPng(data) || data.Length < 24)
            {
                return Task.FromResult<(int Width, int Height)?>(null);
            }

            return Task.FromResult<(int Width, int Height)?>((System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data[16..20]),
                System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data[20..24])));
        }

        public string MimeOf(ReadOnlySpan<byte> data) => IsPng(data) ? "image/png" : IsJpeg(data) ? "image/jpeg" : "application/octet-stream";
    }
}
