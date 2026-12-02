namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Spieler-Zertifikat von Mojang samt privatem Schlüssel (PKCS#8). Bleibt im Speicher und wird nie gespeichert oder
    /// an den Dienst geschickt; der Launcher unterschreibt damit nur.
    /// </summary>
    public sealed record PlayerCertificate(string Uuid, string PublicKey, string PublicKeySignature, long ExpiresAt, byte[] PrivateKey);
}
