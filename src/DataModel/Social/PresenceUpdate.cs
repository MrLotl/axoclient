namespace AxoClient.DataModel.Social
{
    /// <summary>Statusänderung eines Freundes über den Push-Kanal.</summary>
    public sealed record PresenceUpdate(string Uuid, PresenceState State, long? Since, string? Join);
}
