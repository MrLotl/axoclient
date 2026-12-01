namespace AxoClient.DataModel.Social
{
    public sealed record AdminLogEntry(long Id, string Actor, string Action, string? Target, string? Detail, long Created);
}
