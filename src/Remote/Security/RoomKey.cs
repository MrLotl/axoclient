using System.Buffers.Text;
using System.Security.Cryptography;

namespace AxoClient.Remote.Security
{
    // Wer den Schlüssel eines Raums kennt, darf dort als Server auftreten. Der Name des Raums ist nur sein Hash, so prüft
    // der Dienst das ohne eigene Datenbank.
    public sealed record RoomKey(byte[] Key)
    {
        public static RoomKey Create() => new(RandomNumberGenerator.GetBytes(32));

        public string Token => Base64Url.EncodeToString(Key);

        public string Room => Convert.ToHexStringLower(SHA256.HashData(Key));
    }
}
