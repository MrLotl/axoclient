namespace AxoClient.DataModel.Stats
{
    public sealed record InstancePlaytime(string Id, string Name, long TotalSeconds, long Last30DaysSeconds, long YearSeconds, DateTimeOffset? LastPlayed);
}
