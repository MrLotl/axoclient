using System.Security.Cryptography;

namespace AxoClient.DataModel.Social
{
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

        public string Kid { get; }

        public void Dispose()
        {
            Agreement.Dispose();
            Signing.Dispose();
        }
    }
}
