namespace AxoClient.DataModel.Diagnostics
{
    public sealed record InactiveInstance(string Id, string Name, long Size, DateTimeOffset? LastPlayed, DateTimeOffset CreatedAt);
}
