using System.Drawing;

namespace AxoClient.App.Tray
{
    public sealed class TrayMenuItem
    {
        public string Text { get; init; } = "";

        public string? Detail { get; init; }
        public TrayIconKind Icon { get; init; }

        public Bitmap? Image { get; init; }
        public Color? IconColor { get; init; }

        public int Badge { get; init; }
        public bool Header { get; init; }
        public bool Separator { get; init; }
        public bool Strong { get; init; }
        public bool Danger { get; init; }
        public IReadOnlyList<TrayMenuItem> Children { get; init; } = [];

        public Action? Run { get; init; }

        public bool Selectable => !Separator && (Run != null || Children.Count > 0);
    }
}
