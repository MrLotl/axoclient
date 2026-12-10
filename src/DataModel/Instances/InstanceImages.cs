namespace AxoClient.DataModel.Instances
{
    public sealed class InstanceImages
    {
        public string? Icon { get; set; }
        public string? Banner { get; set; }
        public bool BannerAuto { get; set; } = true;

        public string? ArtSeed { get; set; }

        public bool GradientOnly { get; set; }

        public int PanoramaView { get; set; }
    }
}
