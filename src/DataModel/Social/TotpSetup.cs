namespace AxoClient.DataModel.Social
{
    public sealed record TotpSetup(string Secret, string Uri, string? Qr = null);
}
