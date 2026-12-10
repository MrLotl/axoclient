namespace AxoClient.DataModel.Social
{
    public sealed record TotpStatus(bool Configured, long? ElevatedUntil, long? LockedUntil);
}
