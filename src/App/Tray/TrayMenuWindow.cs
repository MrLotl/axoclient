using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace AxoClient.App.Tray
{
    /// <summary>
    /// Das Menü des Infobereichs im Stil von AxoClient: selbst gezeichnet, mit aufklappbaren Gruppen, Maus und Tastatur.
    /// Schließt sich beim Klick daneben.
    /// </summary>
    public sealed class TrayMenuWindow : LayeredForm
    {
        private const float MenuWidth = 268;
        private const float Shadow = 14;
        private const float EdgePadding = 6;
        private const float RowHeight = 34;
        private const float ChildHeight = 30;
        private const float HeaderHeight = 62;
        private const float SeparatorHeight = 9;
        private readonly TrayFonts _fonts;
        private readonly TrayTheme _theme;
        private readonly TrayIconPainter _icons;
        private readonly HashSet<string> _open = [];
        private IReadOnlyList<TrayMenuItem> _items = [];
        private List<Row> _rows = [];
        private Point _anchor;
        private Point _location;
        private int _selected = -1;

        private sealed record Row(TrayMenuItem Item, bool Child, RectangleF Bounds);

        public TrayMenuWindow(TrayFonts fonts, TrayTheme theme, TrayIconPainter icons)
            : base(activate: true)
        {
            _fonts = fonts;
            _theme = theme;
            _icons = icons;
            KeyPreview = true;
        }

        /// <summary>An der Maus öffnen (Klick auf das Symbol).</summary>
        public void Open(IReadOnlyList<TrayMenuItem> items, Point cursor)
        {
            _items = items;
            _open.Clear();
            _selected = -1;
            _anchor = cursor;
            AdoptScaling(cursor);
            refresh();
            Show();
            TakeFocus();
        }

        /// <summary>Inhalt austauschen, während das Menü offen ist.</summary>
        public void UpdateItems(IReadOnlyList<TrayMenuItem> items)
        {
            if (!Visible)
            {
                return;
            }

            _items = items;
            refresh();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Hide();
        }

        protected override void OnMouseMove(System.Windows.Forms.MouseEventArgs e)
        {
            base.OnMouseMove(e);
            select(rowAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            select(-1);
        }

        protected override void OnMouseUp(System.Windows.Forms.MouseEventArgs e)
        {
            base.OnMouseUp(e);
            run(rowAt(e.Location));
        }

        protected override void OnKeyDown(System.Windows.Forms.KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case System.Windows.Forms.Keys.Escape:
                    Hide();
                    break;
                case System.Windows.Forms.Keys.Down or System.Windows.Forms.Keys.Tab:
                    move(1);
                    break;
                case System.Windows.Forms.Keys.Up:
                    move(-1);
                    break;
                case System.Windows.Forms.Keys.Right when current is { Children.Count: > 0 } item && !_open.Contains(item.Text):
                case System.Windows.Forms.Keys.Left when current is { Children.Count: > 0 } opened && _open.Contains(opened.Text):
                case System.Windows.Forms.Keys.Enter or System.Windows.Forms.Keys.Space:
                    run(_selected);
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }

        protected override bool IsInputKey(System.Windows.Forms.Keys keyData) => true;

        private TrayMenuItem? current => _selected >= 0 && _selected < _rows.Count ? _rows[_selected].Item : null;

        private int rowAt(Point point) => _rows.FindIndex(row => row.Item.Selectable && row.Bounds.Contains(point));

        private void select(int index)
        {
            if (index == _selected)
            {
                return;
            }

            _selected = index;
            draw();
        }

        private void move(int direction)
        {
            if (!_rows.Any(row => row.Item.Selectable))
            {
                return;
            }

            var index = _selected;
            do
            {
                index = (index + direction + _rows.Count) % _rows.Count;
            }
            while (!_rows[index].Item.Selectable);
            select(index);
        }

        private void run(int index)
        {
            if (index < 0 || index >= _rows.Count)
            {
                return;
            }

            var item = _rows[index].Item;
            if (item.Children.Count > 0)
            {
                if (!_open.Remove(item.Text))
                {
                    // Immer nur eine Gruppe offen, sonst wird das Menü zu lang
                    _open.Clear();
                    _open.Add(item.Text);
                }
                refresh();
                return;
            }

            Hide();
            item.Run?.Invoke();
        }

        private void refresh()
        {
            var rows = new List<(TrayMenuItem Item, bool Child, float Height)>();
            foreach (var item in _items)
            {
                rows.Add((item, false, item.Separator ? SeparatorHeight : item.Header ? HeaderHeight : RowHeight));
                if (item.Children.Count > 0 && _open.Contains(item.Text))
                {
                    rows.AddRange(item.Children.Select(child => (child, true, ChildHeight)));
                }
            }

            var left = Px(Shadow);
            var top = (float)Px(Shadow + EdgePadding);
            _rows = [];
            foreach (var (item, child, height) in rows)
            {
                _rows.Add(new Row(item, child, new RectangleF(left + Px(EdgePadding), top, Px(MenuWidth - 2 * EdgePadding), Px(height))));
                top += Px(height);
            }

            var width = Px(MenuWidth + 2 * Shadow);
            var totalHeight = (int)top + Px(EdgePadding + Shadow);
            // Über der Maus und im Arbeitsbereich; klappt eine Gruppe auf, wächst das Menü nach oben
            var area = System.Windows.Forms.Screen.FromPoint(_anchor).WorkingArea;
            var x = Math.Clamp(_anchor.X - width / 2, area.Left - Px(Shadow) + Px(6), Math.Max(area.Left, area.Right - width + Px(Shadow) - Px(6)));
            var fitsAbove = _anchor.Y - totalHeight + Px(Shadow) >= area.Top;
            var y = fitsAbove ? _anchor.Y - totalHeight + Px(Shadow) - Px(6) : _anchor.Y - Px(Shadow) + Px(6);
            y = Math.Clamp(y, area.Top - Px(Shadow) + Px(6), Math.Max(area.Top, area.Bottom - totalHeight + Px(Shadow) - Px(6)));
            _location = new Point(x, y);
            Bounds = new Rectangle(_location, new Size(width, totalHeight));
            draw();
        }

        private void draw()
        {
            using var canvas = render();
            Present(canvas, _location);
        }

        private Bitmap render()
        {
            var canvas = CreateCanvas(Width, Height);
            using var graphics = Graphics.FromImage(canvas);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var frame = new RectangleF(Px(Shadow) + 0.5f, Px(Shadow) + 0.5f, Px(MenuWidth) - 1, Height - 2 * Px(Shadow) - 1);
            _theme.DrawWindow(graphics, frame, Px(10), Px(Shadow));
            for (var index = 0; index < _rows.Count; index++)
            {
                drawRow(graphics, _rows[index], index == _selected);
            }
            return canvas;
        }

        private void drawRow(Graphics graphics, Row row, bool selected)
        {
            var (item, child, bounds) = row;
            if (item.Separator)
            {
                using var pen = new Pen(_theme.Line, 1);
                var y = bounds.Y + (int)(bounds.Height / 2) + 0.5f;
                graphics.DrawLine(pen, bounds.X + Px(6), y, bounds.Right - Px(6), y);
                return;
            }

            if (selected)
            {
                _theme.Fill(graphics, bounds, Px(6), item.Danger ? Color.FromArgb(36, _theme.Red) : _theme.Hover);
            }

            var left = bounds.X + Px(child ? 30 : 10);
            if (item.Header)
            {
                drawHeader(graphics, item, bounds);
                return;
            }

            var color = item.Danger && selected ? _theme.Red : item.Strong || selected ? _theme.Strong : _theme.Text;
            var iconSize = Px(16);
            var icon = new RectangleF(left, bounds.Y + (bounds.Height - iconSize) / 2, iconSize, iconSize);
            if (item.Image != null)
            {
                drawHead(graphics, item.Image, icon, Px(3));
                if (item.IconColor is { } status)
                {
                    using var brush = new SolidBrush(status);
                    graphics.FillEllipse(brush, icon.Right - Px(4), icon.Bottom - Px(4), Px(6), Px(6));
                }
            }
            else
            {
                _icons.Draw(graphics, item.Icon, icon, item.IconColor ?? (item.Danger && selected ? _theme.Red : selected ? _theme.AccentLight : _theme.Muted));
            }

            var right = bounds.Right - Px(10);
            if (item.Children.Count > 0)
            {
                var size = Px(12);
                _icons.Chevron(graphics, new RectangleF(right - size, bounds.Y + (bounds.Height - size) / 2, size, size), _open.Contains(item.Text), _theme.Muted);
                right -= size + Px(6);
            }

            if (item.Badge > 0)
            {
                using var badgeFont = _fonts.Create(Px(11), strong: true);
                var text = item.Badge > 99 ? "99+" : item.Badge.ToString();
                var width = Math.Max(Px(18), graphics.MeasureString(text, badgeFont).Width + Px(6));
                var area = new RectangleF(right - width, bounds.Y + (bounds.Height - Px(18)) / 2, width, Px(18));
                _theme.Fill(graphics, area, Px(9), _theme.Badge);
                drawText(graphics, text, badgeFont, Color.White, area, StringAlignment.Center);
                right = area.X - Px(6);
            }

            using var font = _fonts.Create(Px(13.5f), item.Strong);
            using var detailFont = _fonts.Create(Px(12), strong: false);
            var textLeft = icon.Right + Px(10);
            if (item.Detail is { Length: > 0 } detail)
            {
                var width = Math.Min(graphics.MeasureString(detail, detailFont).Width + Px(2), (right - textLeft) * 0.6f);
                drawText(graphics, detail, detailFont, _theme.Muted, new RectangleF(right - width, bounds.Y, width, bounds.Height), StringAlignment.Far);
                right -= width + Px(6);
            }

            drawText(graphics, item.Text, font, color, new RectangleF(textLeft, bounds.Y, right - textLeft, bounds.Height), StringAlignment.Near);
        }

        private void drawHeader(Graphics graphics, TrayMenuItem item, RectangleF bounds)
        {
            var size = Px(34);
            var head = new RectangleF(bounds.X + Px(10), bounds.Y + Px(8), size, size);
            if (item.Image != null)
            {
                drawHead(graphics, item.Image, head, Px(6));
            }
            else
            {
                _theme.Fill(graphics, head, Px(6), _theme.AccentSoft);
                _icons.Draw(graphics, TrayIconKind.Friends, RectangleF.Inflate(head, -Px(8), -Px(8)), _theme.AccentLight);
            }

            using var font = _fonts.Create(Px(15), strong: true);
            using var detailFont = _fonts.Create(Px(12), strong: false);
            var left = head.Right + Px(11);
            var width = bounds.Right - left - Px(10);
            drawText(graphics, item.Text, font, _theme.Strong, new RectangleF(left, bounds.Y + Px(8), width, Px(20)), StringAlignment.Near);
            var dot = new RectangleF(left + Px(1), bounds.Y + Px(34), Px(7), Px(7));
            using (var brush = new SolidBrush(item.IconColor ?? _theme.Muted))
            {
                graphics.FillEllipse(brush, dot);
            }
            drawText(graphics, item.Detail ?? "", detailFont, _theme.Muted, new RectangleF(dot.Right + Px(6), bounds.Y + Px(28), width - Px(14), Px(18)), StringAlignment.Near);
            // Schmaler Verlauf in den Akzentfarben unter dem Kopf
            using var gradient = new LinearGradientBrush(new PointF(bounds.X, 0), new PointF(bounds.Right, 0), _theme.Accent, Color.FromArgb(0, _theme.AccentEnd));
            graphics.FillRectangle(gradient, bounds.X + Px(10), bounds.Bottom - Px(9), bounds.Width - Px(20), Math.Max(1, Px(1.5f)));
        }

        private void drawHead(Graphics graphics, Bitmap image, RectangleF bounds, float radius)
        {
            var state = graphics.Save();
            using (var clip = _theme.Rounded(bounds, radius))
            {
                graphics.SetClip(clip);
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.DrawImage(image, bounds);
            }
            graphics.Restore(state);
        }

        private void drawText(Graphics graphics, string text, Font font, Color color, RectangleF bounds, StringAlignment alignment)
        {
            using var brush = new SolidBrush(color);
            using var format = new StringFormat(StringFormatFlags.NoWrap)
            {
                Alignment = alignment,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter
            };
            graphics.DrawString(text, font, brush, bounds, format);
        }
    }
}
