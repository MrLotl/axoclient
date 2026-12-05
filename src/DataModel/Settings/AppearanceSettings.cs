namespace AxoClient.DataModel.Settings
{
    public sealed class AppearanceSettings
    {
        /// <summary><c>axo</c>, <c>mint</c>, <c>sunset</c>, <c>midnight</c> oder <c>custom:&lt;id&gt;</c> für einen eigenen Verlauf.</summary>
        public string Preset { get; set; } = "axo";
        public AccentGradient Accent { get; set; } = new("#db2777", "#7c3aed", 135);

        /// <summary>Eigene Verläufe, höchstens <see cref="Appearance.MaxCustomGradients"/>.</summary>
        public List<CustomGradient> CustomGradients { get; set; } = [];

        /// <summary>Skin auf der Startseite winkt einmal nach dem Start des Launchers.</summary>
        public bool WaveOnStart { get; set; } = true;

        /// <summary>Hintergrund der Startseite: Titelbild-Panorama der Minecraft-Version aus den Spieldateien.</summary>
        public bool VersionPanorama { get; set; } = true;

        /// <summary>Hintergrund bewegt sich langsam (Zoom).</summary>
        public bool StageMotion { get; set; } = true;

        /// <summary>Logo in der Titelleiste rein weiß statt farbig.</summary>
        public bool WhiteLogo { get; set; }

        /// <summary>Farblinie im Akzentverlauf unter der Titelleiste.</summary>
        public bool HeaderAccent { get; set; } = true;

        /// <summary>Akzentschimmer im Hintergrund der Titelleiste (hinter dem Logo).</summary>
        public bool HeaderGlow { get; set; } = true;

        /// <summary>Logo in einer eigenen Farbe (<see cref="LogoTint"/>) statt im Verlauf. <see cref="WhiteLogo"/> hat Vorrang.</summary>
        public bool TintLogo { get; set; }

        /// <summary>Farbe des Logos, wenn <see cref="TintLogo"/> an ist (Hex wie <c>#a78bfa</c>).</summary>
        public string LogoTint { get; set; } = "#a78bfa";

        /// <summary>Größe aller Karten (Instanzen, Inhalte, Entdecken): 0 = klein, 1 = groß. Gilt auch für die Zeilen der Listen.</summary>
        public double CardSize { get; set; } = 0.5;
    }
}
