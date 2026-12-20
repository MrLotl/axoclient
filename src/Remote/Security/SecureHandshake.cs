using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AxoClient.Remote.Security
{
    // Baut eine verschlüsselte Verbindung auf: Jede Seite nimmt ein neues Schlüsselpaar (ECDH P-256), dazu kommt das
    // gemeinsame Geheimnis aus Code oder Kopplung. Ohne das Geheimnis kann sich niemand dazwischensetzen, auch der Dienst
    // nicht. Alte Mitschnitte bleiben selbst dann unlesbar, wenn das Geheimnis später bekannt wird.
    public sealed class SecureHandshake : IDisposable
    {
        private const string Protocol = "axo-remote-1";
        private readonly ECDiffieHellman _keys = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        private readonly string _keyId;

        public SecureHandshake(string keyId)
        {
            _keyId = keyId;
        }

        private sealed record Hello(string Protocol, string KeyId, byte[] Key);

        private sealed record Answer(byte[] Key, byte[] Proof);

        // Schritt 1, AxoClient: wer ich bin und mein neuer öffentlicher Schlüssel.
        public byte[] CreateHello() => JsonSerializer.SerializeToUtf8Bytes(new Hello(Protocol, _keyId, _keys.ExportSubjectPublicKeyInfo()));

        // Schritt 2, Server-Programm: antwortet mit seinem Schlüssel und dem Beweis, dass es das Geheimnis kennt.
        // Ob AxoClient es auch kennt, zeigt erst dessen erste verschlüsselte Nachricht. Vorher nichts Vertrauliches senden.
        public static (string KeyId, byte[] Answer, SecureSession Session)? Accept(byte[] message, Func<string, byte[]?> secretOf)
        {
            try
            {
                if (JsonSerializer.Deserialize<Hello>(message) is not { Protocol: Protocol, KeyId.Length: <= 64, Key: not null } hello
                    || secretOf(hello.KeyId) is not { } secret)
                {
                    return null;
                }

                using var handshake = new SecureHandshake(hello.KeyId);
                var own = handshake._keys.ExportSubjectPublicKeyInfo();
                var derived = handshake.derive(hello.Key, secret, hello.Key, own);
                var answer = JsonSerializer.SerializeToUtf8Bytes(new Answer(own, proof(derived)));
                return (hello.KeyId, answer, new SecureSession(derived[32..64], derived[..32]));
            }
            catch (Exception exception) when (exception is JsonException or CryptographicException)
            {
                return null;
            }
        }

        // Schritt 3, AxoClient: prüft den Beweis. null heißt falsches Geheimnis oder jemand sitzt dazwischen.
        public SecureSession? Finish(byte[] message, byte[] secret)
        {
            try
            {
                if (JsonSerializer.Deserialize<Answer>(message) is not { Key: not null, Proof: not null } answer)
                {
                    return null;
                }

                var derived = derive(answer.Key, secret, _keys.ExportSubjectPublicKeyInfo(), answer.Key);
                return CryptographicOperations.FixedTimeEquals(proof(derived), answer.Proof)
                    ? new SecureSession(derived[..32], derived[32..64])
                    : null;
            }
            catch (Exception exception) when (exception is JsonException or CryptographicException)
            {
                return null;
            }
        }

        // 32 Byte AxoClient → Server, 32 Byte Server → AxoClient, 32 Byte für den Beweis.
        private byte[] derive(byte[] otherKey, byte[] secret, byte[] clientKey, byte[] hostKey)
        {
            using var other = ECDiffieHellman.Create();
            other.ImportSubjectPublicKeyInfo(otherKey, out _);
            if (other.KeySize != 256)
            {
                throw new CryptographicException("Falsche Kurve");
            }

            using var publicKey = other.PublicKey;
            byte[] shared = _keys.DeriveRawSecretAgreement(publicKey);
            using var transcript = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var part in new[] { Encoding.UTF8.GetBytes(Protocol), Encoding.UTF8.GetBytes(_keyId), clientKey, hostKey })
            {
                var length = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(length, part.Length);
                transcript.AppendData(length);
                transcript.AppendData(part);
            }

            return HKDF.DeriveKey(HashAlgorithmName.SHA256, [.. shared, .. secret], 96, transcript.GetHashAndReset(), Encoding.UTF8.GetBytes(Protocol + " keys"));
        }

        private static byte[] proof(byte[] derived) => HMACSHA256.HashData(derived.AsSpan(64, 32), "host"u8);

        public void Dispose() => _keys.Dispose();
    }
}
