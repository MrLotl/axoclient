namespace AxoClient.DataModel.Instances
{
    public sealed class InstanceOrigin
    {
        public OriginType Type { get; set; } = OriginType.Empty;

        public string? Source { get; set; }
        public string? ProjectId { get; set; }
        public string? VersionId { get; set; }
        public string? VersionName { get; set; }

        public string? CopiedFrom { get; set; }
    }
}
