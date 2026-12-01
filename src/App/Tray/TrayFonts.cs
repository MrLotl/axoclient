using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace AxoClient.App.Tray
{
    /// <summary>Barlow aus den eingebetteten Dateien, sonst Segoe UI.</summary>
    public sealed class TrayFonts : IDisposable
    {
        private readonly PrivateFontCollection _fonts = new();

        public TrayFonts()
        {
            load("fonts/Barlow-Medium.ttf");
            load("fonts/Barlow-SemiBold.ttf");
        }

        /// <summary>Größe in Bildpunkten.</summary>
        public Font Create(float pixels, bool strong)
        {
            var name = strong ? "Barlow SemiBold" : "Barlow Medium";
            var family = _fonts.Families.FirstOrDefault(candidate => candidate.Name == name);
            return family != null
                ? new Font(family, pixels, FontStyle.Regular, GraphicsUnit.Pixel)
                : new Font("Segoe UI", pixels, strong ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        private void load(string resource)
        {
            using var stream = typeof(TrayFonts).Assembly.GetManifestResourceStream(resource);
            if (stream == null)
            {
                return;
            }

            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            var memory = Marshal.AllocCoTaskMem(bytes.Length);
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            // Der Speicher muss leben, solange die Schrift benutzt wird (bis zum Ende des Prozesses)
            _fonts.AddMemoryFont(memory, bytes.Length);
        }

        public void Dispose() => _fonts.Dispose();
    }
}
