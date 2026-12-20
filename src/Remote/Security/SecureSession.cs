using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace AxoClient.Remote.Security
{
    // Verschlüsselt Nachrichten mit AES-256-GCM. Jede Richtung hat ihren Schlüssel und zählt mit. Eine wiederholte,
    // vertauschte, ausgelassene oder veränderte Nachricht fällt dadurch auf.
    public sealed class SecureSession : IDisposable
    {
        private const int TagSize = 16;
        private const int PartSize = 128 * 1024;
        private const int MaxMessage = 64 * 1024 * 1024;
        private readonly AesGcm _send;
        private readonly AesGcm _receive;
        private readonly MemoryStream _parts = new();
        private ulong _sent;
        private ulong _received;

        public SecureSession(byte[] sendKey, byte[] receiveKey)
        {
            _send = new AesGcm(sendKey, TagSize);
            _receive = new AesGcm(receiveKey, TagSize);
        }

        // Nicht gleichzeitig aufrufen, und die Teile in dieser Reihenfolge verschicken.
        public IEnumerable<byte[]> Seal(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            var offset = 0;
            do
            {
                var length = Math.Min(PartSize, bytes.Length - offset);
                var plain = new byte[length + 1];
                plain[0] = offset + length == bytes.Length ? (byte)1 : (byte)0;
                bytes.AsSpan(offset, length).CopyTo(plain.AsSpan(1));
                var part = new byte[plain.Length + TagSize];
                _send.Encrypt(nonce(_sent++), plain, part.AsSpan(0, plain.Length), part.AsSpan(plain.Length));
                offset += length;
                yield return part;
            }
            while (offset < bytes.Length);
        }

        // null: Es fehlen noch Teile. Wirft CryptographicException, wenn etwas nicht stimmt, dann ist die Verbindung verloren.
        public string? Open(ReadOnlySpan<byte> part)
        {
            if (part.Length < TagSize + 1)
            {
                throw new CryptographicException("Nachricht zu kurz");
            }

            var plain = new byte[part.Length - TagSize];
            _receive.Decrypt(nonce(_received++), part[..plain.Length], part[plain.Length..], plain);
            if (_parts.Length + plain.Length > MaxMessage)
            {
                throw new CryptographicException("Nachricht zu groß");
            }

            _parts.Write(plain, 1, plain.Length - 1);
            if (plain[0] != 1)
            {
                return null;
            }

            var text = Encoding.UTF8.GetString(_parts.GetBuffer(), 0, (int)_parts.Length);
            _parts.SetLength(0);
            return text;
        }

        private static byte[] nonce(ulong counter)
        {
            var nonce = new byte[12];
            BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(4), counter);
            return nonce;
        }

        public void Dispose()
        {
            _send.Dispose();
            _receive.Dispose();
            _parts.Dispose();
        }
    }
}
