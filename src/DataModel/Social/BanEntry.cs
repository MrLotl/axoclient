namespace AxoClient.DataModel.Social
{
    /// <summary>Gesperrter Spieler; <c>Until</c> fehlt bei einer unbefristeten Sperre.</summary>
    public sealed record BanEntry(string Uuid, string Name, string? Reason, long? Until, long Created);
}
