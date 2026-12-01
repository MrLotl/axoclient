using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace AxoClient.App.Tray
{
    /// <summary>
    /// Rahmenloses Fenster, dessen Bild Deckkraft je Bildpunkt hat (runde Ecken, Schatten). Grundlage für das Menü im
    /// Infobereich und die Benachrichtigungen.
    /// </summary>
    public abstract class LayeredForm : System.Windows.Forms.Form
    {
        private const int WsExLayered = 0x00080000;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExTopMost = 0x00000008;
        private const int WsExNoActivate = 0x08000000;
        private readonly bool _activate;

        protected LayeredForm(bool activate)
        {
            _activate = activate;
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.None;
            Text = "AxoClient";
        }

        /// <summary>1 = 100 % Skalierung.</summary>
        protected float Scaling { get; private set; } = 1;

        protected override bool ShowWithoutActivation => !_activate;

        protected override System.Windows.Forms.CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= WsExLayered | WsExToolWindow | WsExTopMost | (_activate ? 0 : WsExNoActivate);
                return parameters;
            }
        }

        /// <summary>Skalierung des Bildschirms an dieser Stelle übernehmen.</summary>
        protected void AdoptScaling(Point point)
        {
            var monitor = MonitorFromPoint(new NativePoint { X = point.X, Y = point.Y }, 2);
            Scaling = monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96f : 1;
        }

        protected int Px(float value) => (int)Math.Round(value * Scaling);

        /// <summary>Bild ins Fenster übernehmen; Größe und Lage des Fensters folgen dem Bild.</summary>
        protected void Present(Bitmap bitmap, Point location, byte opacity = 255)
        {
            var screen = GetDC(IntPtr.Zero);
            var memory = CreateCompatibleDC(screen);
            var handle = bitmap.GetHbitmap(Color.FromArgb(0));
            var old = SelectObject(memory, handle);
            try
            {
                var position = new NativePoint { X = location.X, Y = location.Y };
                var size = new NativePoint { X = bitmap.Width, Y = bitmap.Height };
                var source = new NativePoint();
                var blend = new BlendFunction { SourceConstantAlpha = opacity, AlphaFormat = 1 };
                UpdateLayeredWindow(Handle, screen, ref position, ref size, memory, ref source, 0, ref blend, 2);
            }
            finally
            {
                SelectObject(memory, old);
                DeleteObject(handle);
                DeleteDC(memory);
                _ = ReleaseDC(IntPtr.Zero, screen);
            }
        }

        protected Bitmap CreateCanvas(int width, int height) => new(Math.Max(1, width), Math.Max(1, height), PixelFormat.Format32bppPArgb);

        protected void TakeFocus()
        {
            SetForegroundWindow(Handle);
            Activate();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BlendFunction
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, ref NativePoint position, ref NativePoint size, IntPtr memory,
            ref NativePoint source, int key, ref BlendFunction blend, int flags);
    }
}
