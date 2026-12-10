namespace AxoClient.DataModel.Instances
{
    public sealed class PlaceEntry
    {
        public string Kind { get; set; } = "";
        public string Id { get; set; } = "";
        public long Seconds { get; set; }
        public DateTimeOffset? LastPlayed { get; set; }
    }
}
