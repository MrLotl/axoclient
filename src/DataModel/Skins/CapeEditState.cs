using AxoClient.Common;

namespace AxoClient.DataModel.Skins
{
    public sealed class CapeEditState : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public int Width { get; set; } = 10;
        public int Height { get; set; } = 16;
        public CapeImport? Import { get; set; }

        public List<string>? Pixels { get; set; }
    }
}
