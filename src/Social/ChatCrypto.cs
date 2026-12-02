using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AxoClient.DataModel.Social;

namespace AxoClient.Social
{
    /// <summary>
    /// Ende-zu-Ende-Verschlüsselung des Chats, nur mit Bordmitteln von .NET (P-256, HKDF-SHA256, AES-256-GCM, ECDSA).
    ///
    /// Jede Nachricht bekommt einen zufälligen Inhaltsschlüssel. Mit ihm wird der Text samt Unterschrift des Absenders
    /// verschlüsselt (AES-256-GCM, der Kanal als zusätzliche Daten: eine Nachricht lässt sich nicht in einen anderen Verlauf
    /// verschieben). Den Inhaltsschlüssel bekommt jedes Gerät der Empfänger und des Absenders einzeln, verschlüsselt mit
    /// einem Schlüssel aus ECDH zwischen einem Einmal-Schlüssel und dem Geräteschlüssel. Gruppen brauchen so keinen
    /// gemeinsamen Schlüssel: wer die Gruppe verlässt, bekommt ab da einfach nichts mehr.
    ///
    /// Die Unterschrift (ECDSA über Kanal, Absender, Zeit und Text) beweist den Absender, auch gegenüber dem Dienst, wenn
    /// jemand eine Nachricht meldet. Das Format steht ebenso in service/src/v2/keys.js (signedText).
    /// </summary>
    internal static class ChatCrypto
    {
        public const int Version = 1;
        public const int MaxTextLength = 500;
        private const int KeySize = 32;
        private const int NonceSize = 12;
        private const int TagSize = 16;

        /// <summary>Kennung eines Geräteschlüssels: die ersten 16 Byte von SHA-256 über den öffentlichen ECDH-Schlüssel.</summary>
        public static string KeyId(byte[] agreementSpki) => Convert.ToHexStringLower(SHA256.HashData(agreementSpki))[..32];

        /// <summary>Was der Absender unterschreibt; gleicher Aufbau wie im Dienst.</summary>
        public static string SignedText(string channel, string sender, long timestamp, string text) =>
            $"axoclient-chat-v1\n{channel}\n{sender}\n{timestamp}\n{text}";

        /// <summary>Was der Spieler mit seinem Mojang-Schlüssel unterschreibt, um die Geräteschlüssel als seine auszuweisen.</summary>
        public static string BindingMessage(string uuid, string agreement, string signing) => $"axoclient:keys:v1:{uuid}:{agreement}:{signing}";

        public static string DirectChannel(string a, string b) => string.CompareOrdinal(a, b) < 0 ? $"dm:{a}:{b}" : $"dm:{b}:{a}";

        public static string PartyChannel(string partyId) => "party:" + partyId;

        /// <summary>Verschlüsselt <paramref name="text"/> für alle <paramref name="recipients"/> (öffentliche ECDH-Schlüssel je Kennung).</summary>
        public static Envelope Seal(string channel, string sender, string text, long timestamp, DeviceKeyPair me,
            IReadOnlyDictionary<string, byte[]> recipients)
        {
            if (recipients.Count == 0)
            {
                throw new ArgumentException("Keine Empfänger", nameof(recipients));
            }

            var signature = me.Signing.SignData(Encoding.UTF8.GetBytes(SignedText(channel, sender, timestamp, text)), HashAlgorithmName.SHA256);
            var payload = JsonSerializer.SerializeToUtf8Bytes(new Payload(text, timestamp, me.Kid, Convert.ToBase64String(signature)));

            var contentKey = RandomNumberGenerator.GetBytes(KeySize);
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var content = encrypt(contentKey, nonce, payload, Encoding.UTF8.GetBytes(channel));
            CryptographicOperations.ZeroMemory(payload);

            using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var ephemeralSpki = ephemeral.ExportSubjectPublicKeyInfo();
            var keys = new List<EnvelopeKey>(recipients.Count);
            foreach (var (kid, agreementSpki) in recipients)
            {
                using var recipient = ECDiffieHellman.Create();
                recipient.ImportSubjectPublicKeyInfo(agreementSpki, out _);
                var wrapKey = wrappingKey(ephemeral.DeriveRawSecretAgreement(recipient.PublicKey), ephemeralSpki, kid);
                var wrapNonce = RandomNumberGenerator.GetBytes(NonceSize);
                keys.Add(new EnvelopeKey(kid, Convert.ToBase64String(wrapNonce),
                    Convert.ToBase64String(encrypt(wrapKey, wrapNonce, contentKey, Encoding.UTF8.GetBytes(kid)))));
                CryptographicOperations.ZeroMemory(wrapKey);
            }
            CryptographicOperations.ZeroMemory(contentKey);
            return new Envelope(Version, Convert.ToBase64String(ephemeralSpki), Convert.ToBase64String(nonce), Convert.ToBase64String(content), keys);
        }

        /// <summary>Entschlüsselt für dieses Gerät, oder null, wenn die Nachricht nicht für es bestimmt oder beschädigt ist.</summary>
        public static Payload? Open(Envelope envelope, string channel, DeviceKeyPair me)
        {
            if (envelope.V != Version || envelope.K.FirstOrDefault(entry => entry.Id == me.Kid) is not { } entry)
            {
                return null;
            }

            byte[]? contentKey = null;
            try
            {
                var ephemeralSpki = Convert.FromBase64String(envelope.E);
                using var ephemeral = ECDiffieHellman.Create();
                ephemeral.ImportSubjectPublicKeyInfo(ephemeralSpki, out _);
                var wrapKey = wrappingKey(me.Agreement.DeriveRawSecretAgreement(ephemeral.PublicKey), ephemeralSpki, me.Kid);
                contentKey = decrypt(wrapKey, Convert.FromBase64String(entry.N), Convert.FromBase64String(entry.W), Encoding.UTF8.GetBytes(me.Kid));
                CryptographicOperations.ZeroMemory(wrapKey);
                var payload = decrypt(contentKey, Convert.FromBase64String(envelope.N), Convert.FromBase64String(envelope.C), Encoding.UTF8.GetBytes(channel));
                return JsonSerializer.Deserialize<Payload>(payload) is { Text: not null, Kid: not null, Signature: not null } result ? result : null;
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException or JsonException or ArgumentException)
            {
                return null;
            }
            finally
            {
                if (contentKey != null)
                {
                    CryptographicOperations.ZeroMemory(contentKey);
                }
            }
        }

        /// <summary>Stimmt die Unterschrift des Absenders (mit seinem öffentlichen Signaturschlüssel)?</summary>
        public static bool Verify(Payload payload, string channel, string sender, byte[] signingSpki)
        {
            try
            {
                using var key = ECDsa.Create();
                key.ImportSubjectPublicKeyInfo(signingSpki, out _);
                return key.VerifyData(Encoding.UTF8.GetBytes(SignedText(channel, sender, payload.Timestamp, payload.Text)),
                    Convert.FromBase64String(payload.Signature), HashAlgorithmName.SHA256);
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException)
            {
                return false;
            }
        }

        /// <summary>
        /// Gehört dieser Geräteschlüssel zu <paramref name="uuid"/>? Mojang hat den Spieler-Schlüssel für die UUID
        /// unterschrieben, und der Spieler-Schlüssel die Geräteschlüssel. Der Dienst kann so keinen eigenen unterschieben.
        /// </summary>
        public static bool IsAuthentic(string uuid, DeviceKey key, IEnumerable<string> mojangKeys)
        {
            try
            {
                var playerKey = Convert.FromBase64String(key.Certificate.Key);
                var certified = new byte[24 + playerKey.Length];
                Convert.FromHexString(uuid).CopyTo(certified, 0);
                System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(certified.AsSpan(16), key.Certificate.ExpiresAt);
                playerKey.CopyTo(certified, 24);
                var certificateSignature = Convert.FromBase64String(key.Certificate.Signature);
                var issued = mojangKeys.Any(mojang =>
                {
                    using var rsa = RSA.Create();
                    rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(mojang), out _);
                    return rsa.VerifyData(certified, certificateSignature, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);
                });
                if (!issued || KeyId(Convert.FromBase64String(key.Agreement)) != key.Kid)
                {
                    return false;
                }

                using var player = RSA.Create();
                player.ImportSubjectPublicKeyInfo(playerKey, out _);
                return player.VerifyData(Encoding.UTF8.GetBytes(BindingMessage(uuid, key.Agreement, key.Signing)),
                    Convert.FromBase64String(key.Signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException or ArgumentException)
            {
                return false;
            }
        }

        private static byte[] wrappingKey(byte[] sharedSecret, byte[] ephemeralSpki, string kid)
        {
            var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, KeySize, ephemeralSpki, Encoding.UTF8.GetBytes("axoclient-wrap-v1|" + kid));
            CryptographicOperations.ZeroMemory(sharedSecret);
            return key;
        }

        private static byte[] encrypt(byte[] key, byte[] nonce, byte[] plaintext, byte[] associatedData)
        {
            var output = new byte[plaintext.Length + TagSize];
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plaintext, output.AsSpan(0, plaintext.Length), output.AsSpan(plaintext.Length), associatedData);
            return output;
        }

        private static byte[] decrypt(byte[] key, byte[] nonce, byte[] sealedData, byte[] associatedData)
        {
            if (nonce.Length != NonceSize || sealedData.Length < TagSize)
            {
                throw new CryptographicException("Beschädigt");
            }

            var output = new byte[sealedData.Length - TagSize];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, sealedData.AsSpan(0, output.Length), sealedData.AsSpan(output.Length), output, associatedData);
            return output;
        }

        /// <summary>Die verschlüsselte Nachricht, so wie der Dienst sie speichert.</summary>
        public sealed record Envelope(
            [property: JsonPropertyName("v")] int V,
            [property: JsonPropertyName("e")] string E,
            [property: JsonPropertyName("n")] string N,
            [property: JsonPropertyName("c")] string C,
            [property: JsonPropertyName("k")] List<EnvelopeKey> K);

        /// <summary>Inhaltsschlüssel für ein Gerät (Kennung, Nonce, verschlüsselter Schlüssel).</summary>
        public sealed record EnvelopeKey(
            [property: JsonPropertyName("id")] string Id,
            [property: JsonPropertyName("n")] string N,
            [property: JsonPropertyName("w")] string W);

        /// <summary>Der verschlüsselte Inhalt: Text, Zeit und Unterschrift des Absenders mit Kennung seines Geräteschlüssels.</summary>
        public sealed record Payload(
            [property: JsonPropertyName("t")] string Text,
            [property: JsonPropertyName("ts")] long Timestamp,
            [property: JsonPropertyName("kid")] string Kid,
            [property: JsonPropertyName("s")] string Signature);
    }
}
