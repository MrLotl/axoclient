using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AxoClient.DataModel.Social;
using AxoClient.Social;

namespace AxoClient.Tests
{
    /// <summary>Ende-zu-Ende-Verschlüsselung des Chats: wer lesen kann, wer nicht, und dass sich nichts unbemerkt ändern lässt.</summary>
    public class ChatCryptoTests
    {
        private const string Anna = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string Ben = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        private static Dictionary<string, byte[]> recipients(params DeviceKeyPair[] devices) =>
            devices.ToDictionary(device => device.Kid, device => device.AgreementSpki);

        [Fact]
        public void NurEmpfaengerUndEigeneGeraeteKoennenLesen()
        {
            using var anna = DeviceKeyPair.Create();
            using var annaLaptop = DeviceKeyPair.Create();
            using var ben = DeviceKeyPair.Create();
            using var eve = DeviceKeyPair.Create();
            var channel = ChatCrypto.DirectChannel(Ben, Anna);
            Assert.Equal($"dm:{Anna}:{Ben}", channel);

            var sealedMessage = ChatCrypto.Seal(channel, Anna, "Hallo Ben 👋\nzweite Zeile", 1234, anna, recipients(anna, annaLaptop, ben));
            // Über den Dienst: einmal als JSON hin und zurück
            var envelope = JsonSerializer.Deserialize<ChatCrypto.Envelope>(JsonSerializer.Serialize(sealedMessage))!;

            var opened = ChatCrypto.Open(envelope, channel, ben);
            Assert.NotNull(opened);
            Assert.Equal("Hallo Ben 👋\nzweite Zeile", opened.Text);
            Assert.Equal(anna.Kid, opened.Kid);
            Assert.NotNull(ChatCrypto.Open(envelope, channel, annaLaptop));
            Assert.NotNull(ChatCrypto.Open(envelope, channel, anna));
            Assert.Null(ChatCrypto.Open(envelope, channel, eve));
            Assert.Null(ChatCrypto.Open(envelope, "party:" + new string('c', 32), ben));
        }

        [Fact]
        public void UnterschriftUndInhaltSindGegenAenderungenGeschuetzt()
        {
            using var anna = DeviceKeyPair.Create();
            using var ben = DeviceKeyPair.Create();
            var channel = ChatCrypto.DirectChannel(Anna, Ben);
            var envelope = ChatCrypto.Seal(channel, Anna, "Treffen um 8", 1234, anna, recipients(anna, ben));
            var opened = ChatCrypto.Open(envelope, channel, ben)!;

            Assert.True(ChatCrypto.Verify(opened, channel, Anna, anna.SigningSpki));
            Assert.False(ChatCrypto.Verify(opened with { Text = "Treffen um 9" }, channel, Anna, anna.SigningSpki));
            Assert.False(ChatCrypto.Verify(opened, channel, Ben, anna.SigningSpki));
            Assert.False(ChatCrypto.Verify(opened, channel, Anna, ben.SigningSpki));

            var content = Convert.FromBase64String(envelope.C);
            content[3] ^= 1;
            Assert.Null(ChatCrypto.Open(envelope with { C = Convert.ToBase64String(content) }, channel, ben));
        }

        [Fact]
        public void GespeicherteSchluesselBleibenGueltig()
        {
            using var anna = DeviceKeyPair.Create();
            using var ben = DeviceKeyPair.Create();
            var channel = ChatCrypto.DirectChannel(Anna, Ben);
            var envelope = ChatCrypto.Seal(channel, Anna, "x", 1, anna, recipients(anna, ben));
            var (agreement, signing) = ben.Export();
            using var restored = DeviceKeyPair.Import(agreement, signing);
            Assert.Equal(ben.Kid, restored.Kid);
            Assert.Equal("x", ChatCrypto.Open(envelope, channel, restored)?.Text);
        }

        [Fact]
        public void SchluesselGeltenNurMitKetteVonMojangUeberDenSpieler()
        {
            using var mojang = RSA.Create(2048);
            using var player = RSA.Create(2048);
            using var device = DeviceKeyPair.Create();
            using var other = DeviceKeyPair.Create();
            var playerSpki = player.ExportSubjectPublicKeyInfo();
            const long expires = 1_900_000_000_000;
            var certified = new byte[24 + playerSpki.Length];
            Convert.FromHexString(Anna).CopyTo(certified, 0);
            BinaryPrimitives.WriteInt64BigEndian(certified.AsSpan(16), expires);
            playerSpki.CopyTo(certified, 24);
            var agreement = Convert.ToBase64String(device.AgreementSpki);
            var signing = Convert.ToBase64String(device.SigningSpki);
            var key = new DeviceKey(device.Kid, agreement, signing, true,
                new PlayerKeyCertificate(Convert.ToBase64String(playerSpki),
                    Convert.ToBase64String(mojang.SignData(certified, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1)), expires),
                Convert.ToBase64String(player.SignData(Encoding.UTF8.GetBytes(ChatCrypto.BindingMessage(Anna, agreement, signing)),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)));
            string[] mojangKeys = [Convert.ToBase64String(mojang.ExportSubjectPublicKeyInfo())];

            Assert.True(ChatCrypto.IsAuthentic(Anna, key, mojangKeys));
            Assert.False(ChatCrypto.IsAuthentic(Ben, key, mojangKeys));
            Assert.False(ChatCrypto.IsAuthentic(Anna, key with { Signing = Convert.ToBase64String(other.SigningSpki) }, mojangKeys));
            Assert.False(ChatCrypto.IsAuthentic(Anna, key with { Kid = other.Kid }, mojangKeys));
            Assert.False(ChatCrypto.IsAuthentic(Anna, key, MojangKeys.PlayerCertificateKeys));
        }

        [Theory]
        [InlineData("  Hallo\u0007 \n\n\n\n Welt ", "Hallo \n\n Welt")]
        [InlineData("a\r\nb", "a\nb")]
        [InlineData("\t", "")]
        public void TextWirdVorDemVerschluesselnBereinigt(string input, string expected) =>
            Assert.Equal(expected, ChatManager.clean(input));
    }
}
