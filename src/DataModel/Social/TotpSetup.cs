namespace AxoClient.DataModel.Social
{
    /// <summary>Neues Geheimnis zum Übernehmen in eine Authenticator-App (Base32, otpauth-Link und als QR-Code im SVG-Format).</summary>
    public sealed record TotpSetup(string Secret, string Uri, string? Qr = null);
}
