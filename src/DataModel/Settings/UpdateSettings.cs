namespace AxoClient.DataModel.Settings
{
    public sealed class UpdateSettings
    {
        public bool Auto { get; set; }
        public UpdateChannel Channel { get; set; } = UpdateChannel.Stable;

        /// <summary>Von dieser Version ist man zurückgekehrt; sie wird nicht wieder angeboten.</summary>
        public string? SkippedVersion { get; set; }
    }
}
