using AxoClient.Common;
using AxoClient.Instances.Contract;
using AxoClient.Skins.Contract;

namespace AxoClient.Skins
{
    public class SkinFiles : ISkinFiles
    {
        private readonly ITextHelper _textHelper;
        private readonly IImageFormats _imageFormats;
        public const int MaxBytes = 256 * 1024;

        public SkinFiles(ITextHelper textHelper, IImageFormats imageFormats)
        {
            _textHelper = textHelper;
            _imageFormats = imageFormats;
        }

        public async Task<bool> IsValidSkin(byte[] png) =>
            png.Length <= MaxBytes && await _imageFormats.PngSize(png) is (64, 64) or (64, 32);

        public async Task<bool> IsValidCape(byte[] png)
        {
            if (png.Length > 1_572_864 || await _imageFormats.PngSize(png) is not var (width, height))
            {
                return false;
            }

            return width * 32 == height * 64 && width >= 64 && width <= 2048 && (width & (width - 1)) == 0;
        }

        public async Task<string> IdOf(byte[] png) => (await _textHelper.Sha256Hex(png))[..12];
    }
}
