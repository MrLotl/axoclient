using System.Security.Cryptography;
using AxoClient.Instances.Contract;
using AxoClient.Remote.Security;

namespace AxoClient.Remote.Tunnels
{
    // Wohin ein Freund sich verbindet: der Raum beim AxoClient-Dienst und das Geheimnis, mit dem beide Seiten alles Weitere
    // verschlüsseln. Als Text sieht es aus wie eine Server-Adresse und passt damit überall hin, wo AxoClient Adressen verschickt.
    public sealed record TunnelAddress(string Room, byte[] Secret)
    {
        public const string KeyId = "friend";
        private const string Suffix = InviteAddress.Suffix;
        private const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";
        private const int Half = 16;
        private const int Length = 52;

        public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(Half);

        // Der Dienst kennt den Raum nach der ersten Hälfte seines Namens, das hält die Adresse kurz.
        public static string RoomOf(RoomKey key) => key.Room[..(Half * 2)];

        public override string ToString() => encode([.. Convert.FromHexString(Room), .. Secret]) + Suffix;

        public static TunnelAddress? Parse(string? text)
        {
            text = text?.Trim().ToLowerInvariant() ?? "";
            if (text.LastIndexOf(':') is var colon and > 0)
            {
                text = text[..colon];
            }

            return text.Length == Length + Suffix.Length && text.EndsWith(Suffix, StringComparison.Ordinal) && decode(text[..Length]) is { } bytes
                ? new TunnelAddress(Convert.ToHexStringLower(bytes.AsSpan(0, Half)), bytes[Half..])
                : null;
        }

        private static string encode(byte[] bytes)
        {
            var text = new char[Length];
            for (var i = 0; i < text.Length; i++)
            {
                var value = 0;
                for (var bit = i * 5; bit < (i * 5) + 5; bit++)
                {
                    value = (value << 1) | (bit < bytes.Length * 8 ? (bytes[bit / 8] >> (7 - (bit % 8))) & 1 : 0);
                }

                text[i] = Alphabet[value];
            }

            return new string(text);
        }

        private static byte[]? decode(string text)
        {
            var bytes = new byte[Half * 2];
            for (var i = 0; i < text.Length; i++)
            {
                var value = Alphabet.IndexOf(text[i]);
                if (value < 0)
                {
                    return null;
                }

                for (var bit = 0; bit < 5; bit++)
                {
                    var position = (i * 5) + bit;
                    if (position < bytes.Length * 8 && ((value >> (4 - bit)) & 1) == 1)
                    {
                        bytes[position / 8] |= (byte)(0x80 >> (position % 8));
                    }
                }
            }

            return bytes;
        }
    }
}
