using System.Drawing;

namespace AxoClient.App.Tray
{
    /// <summary>Eine Zeile im Menü. Mit <see cref="Children"/> klappt sie beim Anklicken auf.</summary>
    public sealed class TrayMenuItem
    {
        public string Text { get; init; } = "";

        /// <summary>Kleine zweite Zeile (nur Kopf) bzw. Text am rechten Rand.</summary>
        public string? Detail { get; init; }
        public TrayIconKind Icon { get; init; }

        /// <summary>Kopf eines Spielers statt eines Symbols.</summary>
        public Bitmap? Image { get; init; }
        public Color? IconColor { get; init; }

        /// <summary>Zahl in der Akzentfarbe (z. B. Einladungen).</summary>
        public int Badge { get; init; }
        public bool Header { get; init; }
        public bool Separator { get; init; }
        public bool Strong { get; init; }
        public bool Danger { get; init; }
        public IReadOnlyList<TrayMenuItem> Children { get; init; } = [];

        /// <summary><c>null</c>: nicht anklickbar (außer es klappt auf).</summary>
        public Action? Run { get; init; }

        public bool Selectable => !Separator && (Run != null || Children.Count > 0);
    }
}
