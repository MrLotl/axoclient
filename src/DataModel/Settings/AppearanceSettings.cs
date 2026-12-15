namespace AxoClient.DataModel.Settings
{
    public sealed class AppearanceSettings
    {
        public string Preset { get; set; } = "axo";
        public AccentGradient Accent { get; set; } = new("#db2777", "#7c3aed", 135);

        public List<CustomGradient> CustomGradients { get; set; } = [];

        public bool WaveOnStart { get; set; } = true;

        public bool VersionPanorama { get; set; } = true;

        public bool StageMotion { get; set; } = true;

        public bool WhiteLogo { get; set; }

        public bool HeaderAccent { get; set; } = true;

        public bool HeaderGlow { get; set; } = true;

        public bool TintLogo { get; set; }

        public string LogoTint { get; set; } = "#a78bfa";

        public double CardSize { get; set; } = 0.5;

        public string NavLayout { get; set; } = "top";

        public bool SidebarCollapsed { get; set; }
    }
}
