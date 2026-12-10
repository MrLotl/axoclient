using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    public sealed partial class ChatCrypto : IChatCrypto
    {
        private const int Version = 1;
        private const int KeySize = 32;
        private const int NonceSize = 12;
        private const int TagSize = 16;

        private readonly string[] _mojangKeys =
        [
            "MIICIjANBgkqhkiG9w0BAQEFAAOCAg8AMIICCgKCAgEAylB4B6m5lz7jwrcFz6Fd/fnfUhcvlxsTSn5kIK/2aGG1C3kMy4VjhwlxF6BFUSnfxhNswPjh3ZitkBxEAFY25uzkJFRwHwVA9mdwjashXILtR6OqdLXXFVyUPIURLOSWqGNBtb08EN5fMnG8iFLgEJIBMxs9BvF3s3/FhuHyPKiVTZmXY0WY4ZyYqvoKR+XjaTRPPvBsDa4WI2u1zxXMeHlodT3lnCzVvyOYBLXL6CJgByuOxccJ8hnXfF9yY4F0aeL080Jz/3+EBNG8RO4ByhtBf4Ny8NQ6stWsjfeUIvH7bU/4zCYcYOq4WrInXHqS8qruDmIl7P5XXGcabuzQstPf/h2CRAUpP/PlHXcMlvewjmGU6MfDK+lifScNYwjPxRo4nKTGFZf/0aqHCh/EAsQyLKrOIYRE0lDG3bzBh8ogIMLAugsAfBb6M3mqCqKaTMAf/VAjh5FFJnjS+7bE+bZEV0qwax1CEoPPJL1fIQjOS8zj086gjpGRCtSy9+bTPTfTR/SJ+VUB5G2IeCItkNHpJX2ygojFZ9n5Fnj7R9ZnOM+L8nyIjPu3aePvtcrXlyLhH/hvOfIOjPxOlqW+O5QwSFP4OEcyLAUgDdUgyW36Z5mB285uKW/ighzZsOTevVUG2QwDItObIV6i8RCxFbN2oDHyPaO5j1tTaBNyVt8CAwEAAQ==",
            "MIICIjANBgkqhkiG9w0BAQEFAAOCAg8AMIICCgKCAgEAt4t9NPuu7cktclnaH7eZj0omkLcJHeLz5MKsyJEntHZ0INtuBjSSul3Pp3pBeJN8k3ADdcdBLUN90bcAi7WsQqTx3Ft363q3W7TbM8j2iTEdp/0uVspoRt/DP1tkaWFs/w2WwUv9jbVoBUzfUc4pSTIxRwdjmqjZQfvjwKNDbOx3IhP2H0WXodbISejPi1wBZqNW4m1rnZAXp/EpUguxA8mobCa4vUCBkyFDyXdl69/wUSJHyCPmgcMJ364OlAhIqtwVPShBZObvrK/f0BYk6ShJD3N7TFDatSYsIIdcTKRknaIm91s+EsMrdB9U4Yw+ZJ/pyCB4S3vk8zfDCnb0DWIxYH3/EMzaxl77djmTmMzi/JDITup5z3jfWtRZmrAhU2/+W5IO5hEpo3/bCS9PXIY5xb41Lmp2ZO8dXKtyD66Chchy0W129n8vPl2GIruOdrxsjZAHnneyAb9jm0uaGaphwnEnuecX/qgHY6ZMtayvLLsPst8PO6R1vufMy8WqjK+j7LnC1krL7CPDg0NEhyQTmw5l+NCNjSlvB1juM9V4PARg0bYCOkGXm7ydRCjSSH8CJXZpwnd5cBB5WKAX3KPzutRgMi/LFwNSMZzFuUyXaYOZPpD259yqph1LmGqegEdDriACVU+dVEONFMm8eIuBofe7ljmsAFKW9BINwK0CAwEAAQ=="
        ];

        public ChatCrypto()
        {
        }

        internal ChatCrypto(IEnumerable<string> mojangKeys)
        {
            _mojangKeys = mojangKeys.ToArray();
        }

        public int MaxTextLength => 500;

        public Task<string> KeyId(byte[] agreementSpki) => Task.FromResult(Convert.ToHexStringLower(SHA256.HashData(agreementSpki))[..32]);

        public Task<string> SignedText(string channel, string sender, long timestamp, string text) =>
            Task.FromResult($"axoclient-chat-v1\n{channel}\n{sender}\n{timestamp}\n{text}");

        public Task<string> BindingMessage(string uuid, string agreement, string signing) => Task.FromResult($"axoclient:keys:v1:{uuid}:{agreement}:{signing}");

        public Task<string> DirectChannel(string a, string b) => Task.FromResult(string.CompareOrdinal(a, b) < 0 ? $"dm:{a}:{b}" : $"dm:{b}:{a}");

        public Task<string> PartyChannel(string partyId) => Task.FromResult("party:" + partyId);

        public Task<string> Clean(string text) => Task.FromResult(manyBreaks().Replace(controlCharacters().Replace(text.ReplaceLineEndings("\n"), ""), "\n\n").Trim());

        public async Task<ChatDeviceKeys> CreateKeys() =>
            await keysOf(ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256), ECDsa.Create(ECCurve.NamedCurves.nistP256));

        public async Task<ChatDeviceKeys> ImportKeys(string agreementPkcs8, string signingPkcs8)
        {
            var agreement = ECDiffieHellman.Create();
            var signing = ECDsa.Create();
            agreement.ImportPkcs8PrivateKey(Convert.FromBase64String(agreementPkcs8), out _);
            signing.ImportPkcs8PrivateKey(Convert.FromBase64String(signingPkcs8), out _);
            return await keysOf(agreement, signing);
        }

        public Task<(string Agreement, string Signing)> ExportKeys(ChatDeviceKeys keys) =>
            Task.FromResult<(string Agreement, string Signing)>((Convert.ToBase64String(keys.Agreement.ExportPkcs8PrivateKey()), Convert.ToBase64String(keys.Signing.ExportPkcs8PrivateKey())));

        private async Task<ChatDeviceKeys> keysOf(ECDiffieHellman agreement, ECDsa signing) =>
            new(agreement, signing, await KeyId(agreement.ExportSubjectPublicKeyInfo()));

        public async Task<ChatEnvelope> Seal(string channel, string sender, string text, long timestamp, ChatDeviceKeys me,
            IReadOnlyDictionary<string, byte[]> recipients)
        {
            if (recipients.Count == 0)
            {
                throw new ArgumentException("Keine Empfänger", nameof(recipients));
            }

            var signature = me.Signing.SignData(Encoding.UTF8.GetBytes(await SignedText(channel, sender, timestamp, text)), HashAlgorithmName.SHA256);
            var payload = JsonSerializer.SerializeToUtf8Bytes(new ChatPayload(text, timestamp, me.Kid, Convert.ToBase64String(signature)));

            var contentKey = RandomNumberGenerator.GetBytes(KeySize);
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var content = await encrypt(contentKey, nonce, payload, Encoding.UTF8.GetBytes(channel));
            CryptographicOperations.ZeroMemory(payload);

            using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var ephemeralSpki = ephemeral.ExportSubjectPublicKeyInfo();
            var keys = new List<ChatEnvelopeKey>(recipients.Count);
            foreach (var (kid, agreementSpki) in recipients)
            {
                using var recipient = ECDiffieHellman.Create();
                recipient.ImportSubjectPublicKeyInfo(agreementSpki, out _);
                var wrapKey = await wrappingKey(ephemeral.DeriveRawSecretAgreement(recipient.PublicKey), ephemeralSpki, kid);
                var wrapNonce = RandomNumberGenerator.GetBytes(NonceSize);
                keys.Add(new ChatEnvelopeKey(kid, Convert.ToBase64String(wrapNonce),
                    Convert.ToBase64String(await encrypt(wrapKey, wrapNonce, contentKey, Encoding.UTF8.GetBytes(kid)))));
                CryptographicOperations.ZeroMemory(wrapKey);
            }
            CryptographicOperations.ZeroMemory(contentKey);
            return new ChatEnvelope(Version, Convert.ToBase64String(ephemeralSpki), Convert.ToBase64String(nonce), Convert.ToBase64String(content), keys);
        }

        public async Task<ChatPayload?> Open(ChatEnvelope envelope, string channel, ChatDeviceKeys me)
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
                var wrapKey = await wrappingKey(me.Agreement.DeriveRawSecretAgreement(ephemeral.PublicKey), ephemeralSpki, me.Kid);
                contentKey = await decrypt(wrapKey, Convert.FromBase64String(entry.N), Convert.FromBase64String(entry.W), Encoding.UTF8.GetBytes(me.Kid));
                CryptographicOperations.ZeroMemory(wrapKey);
                var payload = await decrypt(contentKey, Convert.FromBase64String(envelope.N), Convert.FromBase64String(envelope.C), Encoding.UTF8.GetBytes(channel));
                return JsonSerializer.Deserialize<ChatPayload>(payload) is { Text: not null, Kid: not null, Signature: not null } result ? result : null;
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

        public async Task<bool> Verify(ChatPayload payload, string channel, string sender, byte[] signingSpki)
        {
            try
            {
                using var key = ECDsa.Create();
                key.ImportSubjectPublicKeyInfo(signingSpki, out _);
                return key.VerifyData(Encoding.UTF8.GetBytes(await SignedText(channel, sender, payload.Timestamp, payload.Text)),
                    Convert.FromBase64String(payload.Signature), HashAlgorithmName.SHA256);
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException)
            {
                return false;
            }
        }

        public async Task<bool> IsAuthentic(string uuid, DeviceKey key)
        {
            try
            {
                var playerKey = Convert.FromBase64String(key.Certificate.Key);
                var certified = new byte[24 + playerKey.Length];
                Convert.FromHexString(uuid).CopyTo(certified, 0);
                BinaryPrimitives.WriteInt64BigEndian(certified.AsSpan(16), key.Certificate.ExpiresAt);
                playerKey.CopyTo(certified, 24);
                var certificateSignature = Convert.FromBase64String(key.Certificate.Signature);
                var issued = _mojangKeys.Any(mojang =>
                {
                    using var rsa = RSA.Create();
                    rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(mojang), out _);
                    return rsa.VerifyData(certified, certificateSignature, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);
                });
                if (!issued || await KeyId(Convert.FromBase64String(key.Agreement)) != key.Kid)
                {
                    return false;
                }

                using var player = RSA.Create();
                player.ImportSubjectPublicKeyInfo(playerKey, out _);
                return player.VerifyData(Encoding.UTF8.GetBytes(await BindingMessage(uuid, key.Agreement, key.Signing)),
                    Convert.FromBase64String(key.Signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException or ArgumentException)
            {
                return false;
            }
        }

        private Task<byte[]> wrappingKey(byte[] sharedSecret, byte[] ephemeralSpki, string kid)
        {
            var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, KeySize, ephemeralSpki, Encoding.UTF8.GetBytes("axoclient-wrap-v1|" + kid));
            CryptographicOperations.ZeroMemory(sharedSecret);
            return Task.FromResult(key);
        }

        private Task<byte[]> encrypt(byte[] key, byte[] nonce, byte[] plaintext, byte[] associatedData)
        {
            var output = new byte[plaintext.Length + TagSize];
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plaintext, output.AsSpan(0, plaintext.Length), output.AsSpan(plaintext.Length), associatedData);
            return Task.FromResult(output);
        }

        private Task<byte[]> decrypt(byte[] key, byte[] nonce, byte[] sealedData, byte[] associatedData)
        {
            if (nonce.Length != NonceSize || sealedData.Length < TagSize)
            {
                throw new CryptographicException("Beschädigt");
            }

            var output = new byte[sealedData.Length - TagSize];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, sealedData.AsSpan(0, output.Length), sealedData.AsSpan(output.Length), output, associatedData);
            return Task.FromResult(output);
        }

        [GeneratedRegex(@"[\p{Cc}-[\n]]")]
        private partial Regex controlCharacters();

        [GeneratedRegex(@"\n{3,}")]
        private partial Regex manyBreaks();
    }
}
