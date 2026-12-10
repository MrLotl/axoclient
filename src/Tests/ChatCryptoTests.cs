using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AxoClient.DataModel.Social;
using AxoClient.Social;

namespace AxoClient.Tests
{
    public class ChatCryptoTests
    {
        private const string Anna = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string Ben = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        private readonly ChatCrypto _crypto = new();

        private Task<Dictionary<string, byte[]>> recipients(params ChatDeviceKeys[] devices) =>
            Task.FromResult(devices.ToDictionary(device => device.Kid, device => device.AgreementSpki));

        [Fact]
        public async Task NurEmpfaengerUndEigeneGeraeteKoennenLesen()
        {
            using var anna = await _crypto.CreateKeys();
            using var annaLaptop = await _crypto.CreateKeys();
            using var ben = await _crypto.CreateKeys();
            using var eve = await _crypto.CreateKeys();
            var channel = await _crypto.DirectChannel(Ben, Anna);
            Assert.Equal($"dm:{Anna}:{Ben}", channel);

            var sealedMessage = await _crypto.Seal(channel, Anna, "Hallo Ben 👋\nzweite Zeile", 1234, anna, await recipients(anna, annaLaptop, ben));
            var envelope = JsonSerializer.Deserialize<ChatEnvelope>(JsonSerializer.Serialize(sealedMessage))!;

            var opened = await _crypto.Open(envelope, channel, ben);
            Assert.NotNull(opened);
            Assert.Equal("Hallo Ben 👋\nzweite Zeile", opened.Text);
            Assert.Equal(anna.Kid, opened.Kid);
            Assert.NotNull(await _crypto.Open(envelope, channel, annaLaptop));
            Assert.NotNull(await _crypto.Open(envelope, channel, anna));
            Assert.Null(await _crypto.Open(envelope, channel, eve));
            Assert.Null(await _crypto.Open(envelope, "party:" + new string('c', 32), ben));
        }

        [Fact]
        public async Task UnterschriftUndInhaltSindGegenAenderungenGeschuetzt()
        {
            using var anna = await _crypto.CreateKeys();
            using var ben = await _crypto.CreateKeys();
            var channel = await _crypto.DirectChannel(Anna, Ben);
            var envelope = await _crypto.Seal(channel, Anna, "Treffen um 8", 1234, anna, await recipients(anna, ben));
            var opened = (await _crypto.Open(envelope, channel, ben))!;

            Assert.True(await _crypto.Verify(opened, channel, Anna, anna.SigningSpki));
            Assert.False(await _crypto.Verify(opened with { Text = "Treffen um 9" }, channel, Anna, anna.SigningSpki));
            Assert.False(await _crypto.Verify(opened, channel, Ben, anna.SigningSpki));
            Assert.False(await _crypto.Verify(opened, channel, Anna, ben.SigningSpki));

            var content = Convert.FromBase64String(envelope.C);
            content[3] ^= 1;
            Assert.Null(await _crypto.Open(envelope with { C = Convert.ToBase64String(content) }, channel, ben));
        }

        [Fact]
        public async Task GespeicherteSchluesselBleibenGueltig()
        {
            using var anna = await _crypto.CreateKeys();
            using var ben = await _crypto.CreateKeys();
            var channel = await _crypto.DirectChannel(Anna, Ben);
            var envelope = await _crypto.Seal(channel, Anna, "x", 1, anna, await recipients(anna, ben));
            var (agreement, signing) = await _crypto.ExportKeys(ben);
            using var restored = await _crypto.ImportKeys(agreement, signing);
            Assert.Equal(ben.Kid, restored.Kid);
            Assert.Equal("x", (await _crypto.Open(envelope, channel, restored))?.Text);
        }

        [Fact]
        public async Task SchluesselGeltenNurMitKetteVonMojangUeberDenSpieler()
        {
            using var mojang = RSA.Create(2048);
            using var player = RSA.Create(2048);
            using var device = await _crypto.CreateKeys();
            using var other = await _crypto.CreateKeys();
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
                Convert.ToBase64String(player.SignData(Encoding.UTF8.GetBytes(await _crypto.BindingMessage(Anna, agreement, signing)),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)));
            var crypto = new ChatCrypto([Convert.ToBase64String(mojang.ExportSubjectPublicKeyInfo())]);

            Assert.True(await crypto.IsAuthentic(Anna, key));
            Assert.False(await crypto.IsAuthentic(Ben, key));
            Assert.False(await crypto.IsAuthentic(Anna, key with { Signing = Convert.ToBase64String(other.SigningSpki) }));
            Assert.False(await crypto.IsAuthentic(Anna, key with { Kid = other.Kid }));
            Assert.False(await _crypto.IsAuthentic(Anna, key));
        }

        [Theory]
        [InlineData("  Hallo\u0007 \n\n\n\n Welt ", "Hallo \n\n Welt")]
        [InlineData("a\r\nb", "a\nb")]
        [InlineData("\t", "")]
        public async Task TextWirdVorDemVerschluesselnBereinigt(string input, string expected) =>
            Assert.Equal(expected, await _crypto.Clean(input));
    }
}
