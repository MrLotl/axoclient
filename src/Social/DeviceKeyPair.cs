using System.Security.Cryptography;

namespace AxoClient.Social
{
    /// <summary>
    /// Die privaten Chat-Schlüssel dieses Geräts (je Konto): ECDH zum Entschlüsseln, ECDSA zum Unterschreiben. Sie
    /// verlassen den PC nie; gespeichert werden sie wie die Tokens per DPAPI.
    /// </summary>
    internal sealed class DeviceKeyPair : IDisposable
    {
        private DeviceKeyPair(ECDiffieHellman agreement, ECDsa signing)
        {
            Agreement = agreement;
            Signing = signing;
            AgreementSpki = agreement.ExportSubjectPublicKeyInfo();
            SigningSpki = signing.ExportSubjectPublicKeyInfo();
            Kid = ChatCrypto.KeyId(AgreementSpki);
        }

        public ECDiffieHellman Agreement { get; }
        public ECDsa Signing { get; }
        public byte[] AgreementSpki { get; }
        public byte[] SigningSpki { get; }
        public string Kid { get; }

        public static DeviceKeyPair Create() =>
            new(ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256), ECDsa.Create(ECCurve.NamedCurves.nistP256));

        /// <summary>Aus den gespeicherten privaten Schlüsseln (PKCS#8, Base64).</summary>
        public static DeviceKeyPair Import(string agreementPkcs8, string signingPkcs8)
        {
            var agreement = ECDiffieHellman.Create();
            var signing = ECDsa.Create();
            agreement.ImportPkcs8PrivateKey(Convert.FromBase64String(agreementPkcs8), out _);
            signing.ImportPkcs8PrivateKey(Convert.FromBase64String(signingPkcs8), out _);
            return new DeviceKeyPair(agreement, signing);
        }

        public (string Agreement, string Signing) Export() =>
            (Convert.ToBase64String(Agreement.ExportPkcs8PrivateKey()), Convert.ToBase64String(Signing.ExportPkcs8PrivateKey()));

        public void Dispose()
        {
            Agreement.Dispose();
            Signing.Dispose();
        }
    }
}
