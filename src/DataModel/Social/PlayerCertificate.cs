namespace AxoClient.DataModel.Social
{
    public sealed record PlayerCertificate(string Uuid, string PublicKey, string PublicKeySignature, long ExpiresAt, byte[] PrivateKey);
}
