using System.Drawing;
using System.Drawing.Drawing2D;
using AxoClient.Settings.Contract;

namespace AxoClient.App.Tray
{
    /// <summary>Farben und Grundformen der selbst gezeichneten Fenster, passend zur Oberfläche (app.css).</summary>
    public sealed class TrayTheme
    {
        private readonly ISettingsService _settings;

        public TrayTheme(ISettingsService settings)
        {
            _settings = settings;
        }

        public Color Background { get; } = Color.FromArgb(246, 20, 21, 25);
        public Color Border { get; } = Color.FromArgb(40, 255, 255, 255);
        public Color Line { get; } = Color.FromArgb(22, 255, 255, 255);
        public Color Hover { get; } = Color.FromArgb(20, 255, 255, 255);
        public Color Strong { get; } = Color.White;
        public Color Text { get; } = Color.FromArgb(220, 218, 213);
        public Color Muted { get; } = Color.FromArgb(139, 138, 134);
        public Color Green { get; } = Color.FromArgb(127, 224, 169);
        public Color Red { get; } = Color.FromArgb(255, 133, 115);
        public Color Badge { get; } = Color.FromArgb(242, 97, 122);

        public Color Accent => parse(_settings.Current.Appearance.Accent.From, Color.FromArgb(219, 39, 119));
        public Color AccentEnd => parse(_settings.Current.Appearance.Accent.To, Color.FromArgb(124, 58, 237));

        /// <summary>Wie <c>--accent-light</c>: 55 % Akzent, 45 % Weiß, lesbar auf Dunkel.</summary>
        public Color AccentLight => mix(Accent, Color.White, 0.55f);

        public Color AccentSoft => Color.FromArgb(42, Accent);

        public GraphicsPath Rounded(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            var diameter = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        public void Fill(Graphics graphics, RectangleF bounds, float radius, Color color)
        {
            using var path = Rounded(bounds, radius);
            using var brush = new SolidBrush(color);
            graphics.FillPath(brush, path);
        }

        /// <summary>Weicher Schatten, Fläche und Rand eines Fensters; <paramref name="bounds"/> ohne Schatten.</summary>
        public void DrawWindow(Graphics graphics, RectangleF bounds, float radius, float shadow)
        {
            const int Steps = 12;
            for (var step = Steps; step >= 1; step--)
            {
                var grow = shadow * step / Steps;
                var area = RectangleF.Inflate(bounds, grow, grow);
                area.Offset(0, shadow * 0.25f);
                Fill(graphics, area, radius + grow, Color.FromArgb(9, 0, 0, 0));
            }

            // Unter der leicht durchsichtigen Fläche darf kein Schatten liegen, sonst wird sie fleckig
            using var path = Rounded(bounds, radius);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            using (var brush = new SolidBrush(Background))
            {
                graphics.FillPath(brush, path);
            }
            graphics.CompositingMode = CompositingMode.SourceOver;
            using var pen = new Pen(Border, 1);
            graphics.DrawPath(pen, path);
        }

        private Color parse(string text, Color fallback)
        {
            try
            {
                return ColorTranslator.FromHtml(text);
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException or OverflowException)
            {
                return fallback;
            }
        }

        private Color mix(Color first, Color second, float share) => Color.FromArgb(
            (int)(first.R * share + second.R * (1 - share)),
            (int)(first.G * share + second.G * (1 - share)),
            (int)(first.B * share + second.B * (1 - share)));
    }
}
