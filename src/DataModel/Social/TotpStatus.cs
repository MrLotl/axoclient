namespace AxoClient.DataModel.Social
{
    /// <summary>Zwei-Faktor-Bestätigung für Admins: eingerichtet? Bis wann sind Admin-Aktionen auf diesem Gerät frei?</summary>
    public sealed record TotpStatus(bool Configured, long? ElevatedUntil, long? LockedUntil);
}
