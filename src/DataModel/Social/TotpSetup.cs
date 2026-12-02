namespace AxoClient.DataModel.Social
{
    /// <summary>Neues Geheimnis zum Übernehmen in eine Authenticator-App (Base32 und otpauth-Link).</summary>
    public sealed record TotpSetup(string Secret, string Uri);
}
