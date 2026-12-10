namespace AxoClient.DataModel.Social
{
    public sealed record PlayerKeyCertificate(string Key, string Signature, long ExpiresAt);
}
