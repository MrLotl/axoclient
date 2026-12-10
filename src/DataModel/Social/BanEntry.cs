namespace AxoClient.DataModel.Social
{
    public sealed record BanEntry(string Uuid, string Name, string? Reason, long? Until, long Created);
}
