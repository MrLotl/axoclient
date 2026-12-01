using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace AxoClient.App.Tray
{
    /// <summary>
    /// Eine Benachrichtigung unten rechts im Stil von AxoClient, mit Knöpfen. Nimmt nie den Fokus weg, bleibt unter der Maus
    /// stehen und verschwindet sonst von selbst.
    /// </summary>
    public sealed class ToastWindow : LayeredForm
    {
        private const float ToastWidth = 340;
        private const float Shadow = 14;
        private const float Inset = 14;
        private const int MaxLines = 3;
        private readonly TrayFonts _fonts;
        private readonly TrayTheme _theme;
        private readonly TrayIconPainter _icons;
        private readonly string _title;
        private readonly string _text;
        private readonly Bitmap? _image;
        private readonly TrayIconKind _icon;
        private readonly IReadOnlyList<ToastAction> _actions;
        private readonly Action _clicked;
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
        private readonly DateTime _shownAt = DateTime.UtcNow;
        private DateTime _hideAt;
        private Bitmap? _canvas;
        private List<(RectangleF Bounds, ToastAction Action)> _buttons = [];
        private RectangleF _close;
        private int _hover = -1;
        private bool _closing;
        private DateTime _closingAt;
        private Point _target;
        private float _lift;
        private int _textHeight;

        public ToastWindow(TrayFonts fonts, TrayTheme theme, TrayIconPainter icons, string title, string text, Bitmap? image, TrayIconKind icon,
            IReadOnlyList<ToastAction> actions, Action clicked)
            : base(activate: false)
        {
            _fonts = fonts;
            _theme = theme;
            _icons = icons;
            _title = title;
            _text = text;
            _image = image;
            _icon = icon;
            _actions = actions;
            _clicked = clicked;
            _hideAt = DateTime.UtcNow.AddSeconds(actions.Count > 0 ? 9 : 6);
            AdoptScaling(System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea.Location ?? Point.Empty);
            layout();
            _timer.Tick += (_, _) => tick();
        }

        /// <summary>Wirklich geschlossen.</summary>
        public event Action<ToastWindow>? Gone;

        /// <summary>Höhe ohne Schatten.</summary>
        public int ToastHeight => Height - 2 * Px(Shadow);

        /// <summary>Platz im Stapel: Abstand vom unteren Rand ohne Schatten.</summary>
        public void Place(Rectangle area, int bottomOffset)
        {
            _target = new Point(area.Right - Width + Px(Shadow) - Px(14), area.Bottom - bottomOffset - Height + Px(Shadow));
            if (!Visible)
            {
                _lift = Px(18);
                present();
                Show();
                _timer.Start();
            }
            present();
        }

        public void Dismiss()
        {
            if (!_closing)
            {
                _closing = true;
                _closingAt = DateTime.UtcNow;
            }
        }

        protected override void OnMouseMove(System.Windows.Forms.MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var hover = _buttons.FindIndex(button => button.Bounds.Contains(e.Location));
            if (_close.Contains(e.Location))
            {
                hover = 100;
            }

            if (hover != _hover)
            {
                _hover = hover;
                draw();
                present();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            draw();
            present();
        }

        protected override void OnMouseUp(System.Windows.Forms.MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_closing)
            {
                return;
            }

            Dismiss();
            if (_close.Contains(e.Location) || e.Button != System.Windows.Forms.MouseButtons.Left)
            {
                return;
            }

            var button = _buttons.FirstOrDefault(candidate => candidate.Bounds.Contains(e.Location)).Action;
            (button?.Run ?? _clicked)();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _canvas?.Dispose();
            }
            base.Dispose(disposing);
        }

        private void tick()
        {
            var now = DateTime.UtcNow;
            if (Bounds.Contains(System.Windows.Forms.Cursor.Position) && !_closing)
            {
                _hideAt = now.AddSeconds(3);
            }

            if (!_closing && now > _hideAt)
            {
                Dismiss();
            }

            if (_closing && now - _closingAt > TimeSpan.FromMilliseconds(160))
            {
                _timer.Stop();
                Hide();
                Gone?.Invoke(this);
                return;
            }

            if (_lift > 0)
            {
                // Sanft hochgleiten (ease-out)
                var progress = Math.Clamp((now - _shownAt).TotalMilliseconds / 220, 0, 1);
                _lift = (float)(Px(18) * Math.Pow(1 - progress, 3));
                present();
            }
            else if (_closing)
            {
                present();
            }
            else if (_timer.Interval != 60)
            {
                _timer.Interval = 60;
            }

            if (_closing && _timer.Interval != 15)
            {
                _timer.Interval = 15;
            }
        }

        private void present()
        {
            if (_canvas == null)
            {
                return;
            }

            var opacity = _closing ? 1 - (DateTime.UtcNow - _closingAt).TotalMilliseconds / 160 : 1 - _lift / Math.Max(1, Px(18));
            Present(_canvas, new Point(_target.X, _target.Y + (int)_lift), (byte)(Math.Clamp(opacity, 0, 1) * 255));
        }

        private void layout()
        {
            using var measure = Graphics.FromHwnd(IntPtr.Zero);
            using var textFont = _fonts.Create(Px(13), strong: false);
            var textWidth = Px(ToastWidth - 2 * Inset - 40 - 12);
            // Höchstens drei ganze Zeilen
            var lineHeight = textFont.GetHeight(measure);
            var lines = Math.Clamp((int)Math.Round(measure.MeasureString(_text, textFont, textWidth).Height / lineHeight), 1, MaxLines);
            _textHeight = (int)Math.Ceiling(lineHeight * lines + Px(3));
            var height = Px(Inset + 19) + _textHeight + Px(Inset) + (_actions.Count > 0 ? Px(37) : 0);
            Size = new Size(Px(ToastWidth + 2 * Shadow), Math.Max(height, Px(68)) + 2 * Px(Shadow));
            draw();
        }

        private void draw()
        {
            _canvas?.Dispose();
            _canvas = CreateCanvas(Width, Height);
            using var graphics = Graphics.FromImage(_canvas);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var frame = new RectangleF(Px(Shadow) + 0.5f, Px(Shadow) + 0.5f, Px(ToastWidth) - 1, Height - 2 * Px(Shadow) - 1);
            _theme.DrawWindow(graphics, frame, Px(10), Px(Shadow));

            // Akzentstreifen links
            var state = graphics.Save();
            using (var clip = _theme.Rounded(frame, Px(10)))
            {
                graphics.SetClip(clip);
                using var gradient = new LinearGradientBrush(frame.Location, new PointF(frame.X, frame.Bottom), _theme.Accent, _theme.AccentEnd);
                graphics.FillRectangle(gradient, frame.X, frame.Y, Px(3), frame.Height);
            }
            graphics.Restore(state);

            var icon = new RectangleF(frame.X + Px(Inset + 2), frame.Y + Px(Inset), Px(38), Px(38));
            if (_image != null)
            {
                state = graphics.Save();
                using (var clip = _theme.Rounded(icon, Px(7)))
                {
                    graphics.SetClip(clip);
                    graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                    graphics.DrawImage(_image, icon);
                }
                graphics.Restore(state);
            }
            else
            {
                _theme.Fill(graphics, icon, Px(7), _theme.AccentSoft);
                _icons.Draw(graphics, _icon, RectangleF.Inflate(icon, -Px(9), -Px(9)), _theme.AccentLight);
            }

            using var titleFont = _fonts.Create(Px(14), strong: true);
            using var textFont = _fonts.Create(Px(13), strong: false);
            var left = icon.Right + Px(12);
            var right = frame.Right - Px(Inset);
            _close = new RectangleF(right - Px(16), frame.Y + Px(10), Px(18), Px(18));
            using (var pen = new Pen(_hover == 100 ? _theme.Strong : _theme.Muted, Math.Max(1, Px(1.3f))) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                var cross = RectangleF.Inflate(_close, -Px(5), -Px(5));
                graphics.DrawLine(pen, cross.Left, cross.Top, cross.Right, cross.Bottom);
                graphics.DrawLine(pen, cross.Left, cross.Bottom, cross.Right, cross.Top);
            }

            drawText(graphics, _title, titleFont, _theme.Strong, new RectangleF(left, frame.Y + Px(Inset - 2), _close.X - left - Px(4), Px(20)), StringAlignment.Near, wrap: false);
            drawText(graphics, _text, textFont, _theme.Text, new RectangleF(left, frame.Y + Px(Inset + 19), right - left, _textHeight), StringAlignment.Near, wrap: true);
            drawButtons(graphics, frame, left, right);
        }

        private void drawButtons(Graphics graphics, RectangleF frame, float left, float right)
        {
            _buttons = [];
            using var font = _fonts.Create(Px(13), strong: true);
            var x = left;
            for (var index = 0; index < _actions.Count; index++)
            {
                var action = _actions[index];
                var width = graphics.MeasureString(action.Text, font).Width + Px(22);
                if (x + width > right)
                {
                    break;
                }

                var bounds = new RectangleF(x, frame.Bottom - Px(Inset) - Px(29), width, Px(29));
                var hover = _hover == index;
                if (action.Primary)
                {
                    using var path = _theme.Rounded(bounds, Px(6));
                    using var gradient = new LinearGradientBrush(bounds, _theme.Accent, _theme.AccentEnd, 30f);
                    graphics.FillPath(gradient, path);
                    if (hover)
                    {
                        _theme.Fill(graphics, bounds, Px(6), Color.FromArgb(36, 255, 255, 255));
                    }
                }
                else
                {
                    _theme.Fill(graphics, bounds, Px(6), Color.FromArgb(hover ? 36 : 20, 255, 255, 255));
                }

                drawText(graphics, action.Text, font, Color.White, bounds, StringAlignment.Center, wrap: false);
                _buttons.Add((bounds, action));
                x += width + Px(8);
            }
        }

        private void drawText(Graphics graphics, string text, Font font, Color color, RectangleF bounds, StringAlignment alignment, bool wrap)
        {
            using var brush = new SolidBrush(color);
            using var format = new StringFormat(wrap ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap)
            {
                Alignment = alignment,
                LineAlignment = wrap ? StringAlignment.Near : StringAlignment.Center,
                Trimming = StringTrimming.EllipsisWord
            };
            graphics.DrawString(text, font, brush, bounds, format);
        }
    }
}
