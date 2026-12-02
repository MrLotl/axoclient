namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Öffentliche Schlüssel eines Geräts für die Ende-zu-Ende-Verschlüsselung (P-256, SPKI in Base64). Unterschrieben
    /// mit dem Spieler-Zertifikat von Mojang (<c>Certificate</c>, <c>Signature</c>). <c>Active</c>: das Gerät ist noch
    /// angemeldet und bekommt neue Nachrichten.
    /// </summary>
    public sealed record DeviceKey(string Kid, string Agreement, string Signing, bool Active, PlayerKeyCertificate Certificate, string Signature);
}
