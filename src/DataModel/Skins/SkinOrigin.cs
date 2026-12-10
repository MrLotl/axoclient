namespace AxoClient.DataModel.Skins
{
    public sealed class SkinOrigin
    {
        public SkinOriginType Type { get; set; } = SkinOriginType.Upload;

        public string? Player { get; set; }
    }
}
