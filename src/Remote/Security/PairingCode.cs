using System.Security.Cryptography;

namespace AxoClient.Remote.Security
{
    // Der Code aus der Konsole: 16 Zeichen mit zusammen 80 Bit Zufall. Daraus entstehen der Raum beim AxoClient-Dienst und
    // der Schlüssel für die erste Verbindung. Der Dienst sieht nur den Raum und kann daraus nicht auf den Code schließen.
    public sealed record PairingCode(string Text)
    {
        // Kennzeichnet die erste Verbindung. Danach steht an dieser Stelle die eigene Kennung des gekoppelten AxoClient.
        public const string KeyId = "pair";
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        private const int Length = 16;

        public static PairingCode Create() => new(RandomNumberGenerator.GetString(Alphabet, Length));

        // Verzeiht Kleinschreibung, Striche und die Verwechslungen O/0 und I/L/1.
        public static PairingCode? Parse(string? input)
        {
            var text = new string((input ?? "").ToUpperInvariant().Replace('O', '0').Replace('I', '1').Replace('L', '1')
                .Where(character => character is not ('-' or ' ')).ToArray()).Trim();
            return text.Length == Length && text.All(Alphabet.Contains) ? new PairingCode(text) : null;
        }

        public string Display => string.Join('-', Text.Chunk(4).Select(part => new string(part)));

        public RoomKey Room => new(derive("axo-remote room"));

        public byte[] Secret => derive("axo-remote pairing");

        private byte[] derive(string purpose) =>
            HKDF.DeriveKey(HashAlgorithmName.SHA256, System.Text.Encoding.ASCII.GetBytes(Text), 32, [], System.Text.Encoding.ASCII.GetBytes(purpose));
    }
}
