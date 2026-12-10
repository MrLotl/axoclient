using AxoClient.Common;

namespace AxoClient.Tests
{
    public class QrCodeTests
    {
        private readonly QrCodeHelper _qr = new();

        [Theory]
        [InlineData(1, 21)]
        [InlineData(14, 21)]
        [InlineData(15, 25)]
        [InlineData(110, 45)]
        [InlineData(213, 57)]
        public async Task GroesseRichtetSichNachDerTextlaenge(int length, int size) =>
            Assert.Equal(size, (await _qr.Encode(new string('x', length))).GetLength(0));

        [Fact]
        public async Task ZuLangerTextIstEinFehler() =>
            await Assert.ThrowsAsync<ArgumentException>(async () => await _qr.Encode(new string('x', 214)));

        [Fact]
        public async Task SuchmusterInDenDreiEcken()
        {
            var modules = await _qr.Encode("otpauth://totp/AxoClient:Finn?secret=JBSWY3DPEHPK3PXP&issuer=AxoClient");
            var size = modules.GetLength(0);
            foreach (var (x, y) in new[] { (0, 0), (size - 7, 0), (0, size - 7) })
            {
                Assert.True(modules[y, x] && modules[y + 6, x + 6] && modules[y + 3, x + 3]);
                Assert.False(modules[y + 1, x + 1] || modules[y + 5, x + 5]);
            }
        }

        [Fact]
        public async Task GaloisFeldMultiplikation()
        {
            Assert.Equal(0x02, await _qr.multiply(0x01, 0x02));
            Assert.Equal(0x1D, await _qr.multiply(0x80, 0x02));
            Assert.Equal(0x00, await _qr.multiply(0x53, 0x00));
        }

        [Fact]
        public async Task SvgEnthaeltRuhezoneUndModule()
        {
            var svg = await _qr.Svg("HELLO");
            Assert.StartsWith("<svg", svg);
            Assert.Contains("viewBox=\"0 0 29 29\"", svg);
        }
    }
}
