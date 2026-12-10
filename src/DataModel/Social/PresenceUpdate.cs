namespace AxoClient.DataModel.Social
{
    public sealed record PresenceUpdate(string Uuid, PresenceState State, long? Since, string? Join);
}
