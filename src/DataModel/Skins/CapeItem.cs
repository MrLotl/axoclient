namespace AxoClient.DataModel.Skins
{
    public sealed class CapeItem : ILibraryItem
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string File { get; set; } = "";

        public string Resolution { get; set; } = "10x16";
        public CapeSource Source { get; set; } = CapeSource.Editor;

        public CapeStatus Status { get; set; } = CapeStatus.Local;
        public string? Reason { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
