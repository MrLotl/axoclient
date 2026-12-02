namespace AxoClient.DataModel.Social
{
    /// <summary>Öffentlicher Schlüssel des Spielers, von Mojang für seine UUID unterschrieben (wie für signierte Chatnachrichten).</summary>
    public sealed record PlayerKeyCertificate(string Key, string Signature, long ExpiresAt);
}
