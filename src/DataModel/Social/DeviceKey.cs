namespace AxoClient.DataModel.Social
{
    public sealed record DeviceKey(string Kid, string Agreement, string Signing, bool Active, PlayerKeyCertificate Certificate, string Signature);
}
