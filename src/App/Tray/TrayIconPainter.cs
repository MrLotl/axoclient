using System.Drawing;
using System.Drawing.Drawing2D;

namespace AxoClient.App.Tray
{
    /// <summary>Zeichnet die Symbole als Linien in einem 16er-Raster, scharf in jeder Skalierung.</summary>
    public sealed class TrayIconPainter
    {
        public void Draw(Graphics graphics, TrayIconKind kind, RectangleF bounds, Color color)
        {
            if (kind == TrayIconKind.None)
            {
                return;
            }

            var state = graphics.Save();
            graphics.TranslateTransform(bounds.X, bounds.Y);
            graphics.ScaleTransform(bounds.Width / 16f, bounds.Height / 16f);
            using var pen = new Pen(color, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using var brush = new SolidBrush(color);
            switch (kind)
            {
                case TrayIconKind.Play:
                    graphics.FillPolygon(brush, [new PointF(4.5f, 2.8f), new PointF(13, 8), new PointF(4.5f, 13.2f)]);
                    break;
                case TrayIconKind.Stop:
                    graphics.FillRectangle(brush, 4, 4, 8, 8);
                    break;
                case TrayIconKind.Grid:
                    graphics.DrawRectangle(pen, 2.5f, 2.5f, 4, 4);
                    graphics.DrawRectangle(pen, 9.5f, 2.5f, 4, 4);
                    graphics.DrawRectangle(pen, 2.5f, 9.5f, 4, 4);
                    graphics.DrawRectangle(pen, 9.5f, 9.5f, 4, 4);
                    break;
                case TrayIconKind.Friends:
                    graphics.DrawEllipse(pen, 3.6f, 2.5f, 4.6f, 4.6f);
                    graphics.DrawArc(pen, 1.6f, 9, 8.6f, 9, 180, 180);
                    graphics.DrawArc(pen, 9, 3, 4, 4, 280, 190);
                    graphics.DrawArc(pen, 8, 9.4f, 6.6f, 8, 270, 90);
                    break;
                case TrayIconKind.Mail:
                    graphics.DrawRectangle(pen, 2, 3.5f, 12, 9);
                    graphics.DrawLines(pen, [new PointF(2.3f, 4.3f), new PointF(8, 8.8f), new PointF(13.7f, 4.3f)]);
                    break;
                case TrayIconKind.Chat:
                    graphics.DrawLines(pen, [new PointF(5, 11), new PointF(3, 13.5f), new PointF(3, 3), new PointF(13, 3), new PointF(13, 11), new PointF(5, 11)]);
                    break;
                case TrayIconKind.Eye:
                    graphics.DrawBezier(pen, 1.5f, 8, 4.5f, 2.8f, 11.5f, 2.8f, 14.5f, 8);
                    graphics.DrawBezier(pen, 1.5f, 8, 4.5f, 13.2f, 11.5f, 13.2f, 14.5f, 8);
                    graphics.DrawEllipse(pen, 6, 6, 4, 4);
                    break;
                case TrayIconKind.Server:
                    graphics.DrawRectangle(pen, 2.5f, 2.5f, 11, 4.5f);
                    graphics.DrawRectangle(pen, 2.5f, 9, 11, 4.5f);
                    graphics.FillEllipse(brush, 4.4f, 4, 1.6f, 1.6f);
                    graphics.FillEllipse(brush, 4.4f, 10.5f, 1.6f, 1.6f);
                    break;
                case TrayIconKind.Update:
                    graphics.DrawLine(pen, 8, 2, 8, 10);
                    graphics.DrawLines(pen, [new PointF(4.6f, 6.8f), new PointF(8, 10.2f), new PointF(11.4f, 6.8f)]);
                    graphics.DrawLine(pen, 3, 13.5f, 13, 13.5f);
                    break;
                case TrayIconKind.Window:
                    graphics.DrawRectangle(pen, 2, 3, 12, 10);
                    graphics.DrawLine(pen, 2, 6, 14, 6);
                    break;
                case TrayIconKind.Power:
                    graphics.DrawArc(pen, 3, 3.4f, 10, 10, -55, 290);
                    graphics.DrawLine(pen, 8, 1.8f, 8, 7);
                    break;
                case TrayIconKind.Check:
                    graphics.DrawLines(pen, [new PointF(3, 8.4f), new PointF(6.5f, 11.8f), new PointF(13, 4.6f)]);
                    break;
                case TrayIconKind.Dot:
                    graphics.FillEllipse(brush, 5, 5, 6, 6);
                    break;
            }
            graphics.Restore(state);
        }

        public void Chevron(Graphics graphics, RectangleF bounds, bool open, Color color)
        {
            using var pen = new Pen(color, bounds.Width / 8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            PointF at(float x, float y) => new(bounds.X + bounds.Width * x, bounds.Y + bounds.Height * y);
            graphics.DrawLines(pen, open ? [at(0.25f, 0.38f), at(0.5f, 0.63f), at(0.75f, 0.38f)] : [at(0.38f, 0.25f), at(0.63f, 0.5f), at(0.38f, 0.75f)]);
        }
    }
}
