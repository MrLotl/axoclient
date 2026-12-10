namespace AxoClient.DataModel.Stats
{
    public sealed record PlacePlaytime(string Kind, string Id, string Name, string InstanceId, string InstanceName, long Seconds, DateTimeOffset? LastPlayed);
}
