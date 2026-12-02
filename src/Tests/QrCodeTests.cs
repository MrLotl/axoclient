using AxoClient.Common;

namespace AxoClient.Tests
{
    /// <summary>QR-Encoder: Größe je Version, Suchmuster und Reed-Solomon-Rechnung.</summary>
    public class QrCodeTests
    {
        private readonly QrCodeHelper _qr = new();

        [Theory]
        [InlineData(1, 21)]      // Version 1: bis 14 Byte
        [InlineData(14, 21)]
        [InlineData(15, 25)]
        [InlineData(110, 45)]    // typischer otpauth-Link: Version 7
        [InlineData(213, 57)]    // Version 10, das Maximum
        public void GroesseRichtetSichNachDerTextlaenge(int length, int size) =>
            Assert.Equal(size, _qr.Encode(new string('x', length)).GetLength(0));

        [Fact]
        public void ZuLangerTextIstEinFehler() =>
            Assert.Throws<ArgumentException>(() => _qr.Encode(new string('x', 214)));

        [Fact]
        public void SuchmusterInDenDreiEcken()
        {
            var modules = _qr.Encode("otpauth://totp/AxoClient:Finn?secret=JBSWY3DPEHPK3PXP&issuer=AxoClient");
            var size = modules.GetLength(0);
            foreach (var (x, y) in new[] { (0, 0), (size - 7, 0), (0, size - 7) })
            {
                Assert.True(modules[y, x] && modules[y + 6, x + 6] && modules[y + 3, x + 3]);
                Assert.False(modules[y + 1, x + 1] || modules[y + 5, x + 5]);
            }
        }

        [Fact]
        public void GaloisFeldMultiplikation()
        {
            Assert.Equal(0x02, _qr.multiply(0x01, 0x02));
            Assert.Equal(0x1D, _qr.multiply(0x80, 0x02)); // x^8 = x^4 + x^3 + x^2 + 1
            Assert.Equal(0x00, _qr.multiply(0x53, 0x00));
        }

        [Fact]
        public void SvgEnthaeltRuhezoneUndModule()
        {
            var svg = _qr.Svg("HELLO");
            Assert.StartsWith("<svg", svg);
            Assert.Contains("viewBox=\"0 0 29 29\"", svg);
        }
    }
}
