using System.Security.Cryptography;

namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Die privaten Chat-Schlüssel eines Geräts (je Konto): ECDH zum Entschlüsseln, ECDSA zum Unterschreiben. Sie verlassen
    /// den PC nie; gespeichert werden sie wie die Tokens per DPAPI. Erzeugen und Laden: <c>IChatCrypto</c>.
    /// </summary>
    public sealed class ChatDeviceKeys : IDisposable
    {
        public ChatDeviceKeys(ECDiffieHellman agreement, ECDsa signing, string kid)
        {
            Agreement = agreement;
            Signing = signing;
            AgreementSpki = agreement.ExportSubjectPublicKeyInfo();
            SigningSpki = signing.ExportSubjectPublicKeyInfo();
            Kid = kid;
        }

        public ECDiffieHellman Agreement { get; }
        public ECDsa Signing { get; }
        public byte[] AgreementSpki { get; }
        public byte[] SigningSpki { get; }

        /// <summary>Kennung: die ersten 16 Byte von SHA-256 über den öffentlichen ECDH-Schlüssel, als Hex.</summary>
        public string Kid { get; }

        public void Dispose()
        {
            Agreement.Dispose();
            Signing.Dispose();
        }
    }
}
