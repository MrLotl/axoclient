namespace AxoClient.DataModel.Settings
{
    /// <summary>
    /// Einstellungen zwischen Instanzen teilen: vor dem Start übernimmt jede Instanz das gemeinsame Profil, nach dem Spielen
    /// wandert zurück, was im Spiel geändert wurde. Je Bereich abschaltbar, je Instanz auch ganz (<c>Instance.SyncSettings</c>).
    /// </summary>
    public sealed class SyncSettings
    {
        public bool Enabled { get; set; }
        public bool Keybinds { get; set; } = true;
        public bool Video { get; set; } = true;
        public bool Sound { get; set; } = true;
        public bool Controls { get; set; } = true;

        /// <summary>Sprache, Chat, Barrierefreiheit</summary>
        public bool Interface { get; set; } = true;

        public bool Servers { get; set; } = true;

        /// <summary>Ressourcenpakete (Dateien und Auswahl); kann je nach Paketen viel Platz kosten</summary>
        public bool ResourcePacks { get; set; }
    }
}
