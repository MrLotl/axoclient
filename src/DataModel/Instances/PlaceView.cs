namespace AxoClient.DataModel.Instances
{
    public sealed record PlaceView(string Kind, string Id, string Name, string? IconUrl, long Seconds, DateTimeOffset? LastPlayed, bool Exists);
}
