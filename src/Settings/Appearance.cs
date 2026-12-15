using System.Globalization;
using System.Text.RegularExpressions;
using AxoClient.DataModel.Settings;
using AxoClient.Settings.Contract;

namespace AxoClient.Settings
{
    public partial class Appearance : IAppearance
    {
        public IReadOnlyDictionary<string, AccentGradient> Presets { get; } = new Dictionary<string, AccentGradient>
        {
            ["axo"] = new("#db2777", "#7c3aed", 135),
            ["mint"] = new("#0d9488", "#2563eb", 135),
            ["sunset"] = new("#ea580c", "#db2777", 135),
            ["midnight"] = new("#4f46e5", "#1e3a8a", 135)
        };

        public const int MaxCustomGradients = 12;
        public const string CustomPrefix = "custom:";

        public Task<bool> IsColor(string? value) => Task.FromResult(value != null && hexColor().IsMatch(value));

        public async Task Validate(AppearanceSettings appearanceSettings)
        {
            appearanceSettings.CustomGradients = await (appearanceSettings.CustomGradients ?? []).ToAsyncEnumerable()
                .Where(async (CustomGradient customGradient, CancellationToken _) => customGradient != null && !string.IsNullOrWhiteSpace(customGradient.Id) && customGradient.Id.Length <= 40 && await IsColor(customGradient.From) && await IsColor(customGradient.To))
                .DistinctBy(customGradient => customGradient.Id)
                .Take(MaxCustomGradients)
                .Select(customGradient => customGradient with { Angle = Math.Clamp(customGradient.Angle, 0, 360) })
                .ToListAsync();

            if (!await IsColor(appearanceSettings.LogoTint))
            {
                appearanceSettings.LogoTint = "#a78bfa";
            }

            if (appearanceSettings.NavLayout is not ("top" or "side"))
            {
                appearanceSettings.NavLayout = "top";
            }

            appearanceSettings.CardSize =double.IsFinite(appearanceSettings.CardSize) ? Math.Clamp(appearanceSettings.CardSize, 0, 1) : 0.5;

            var accent = appearanceSettings.Accent;
            if (accent == null || !await IsColor(accent.From) || !await IsColor(accent.To))
            {
                accent = Presets["axo"];
            }

            accent = accent with { Angle = Math.Clamp(accent.Angle, 0, 360) };

            if (appearanceSettings.Preset == "custom" && appearanceSettings.CustomGradients.Count < MaxCustomGradients)
            {
                var id = Guid.NewGuid().ToString("N")[..8];
                appearanceSettings.CustomGradients.Add(new CustomGradient(id, accent.From, accent.To, accent.Angle));
                appearanceSettings.Preset = CustomPrefix + id;
            }

            if (appearanceSettings.Preset?.StartsWith(CustomPrefix, StringComparison.Ordinal) == true)
            {
                var custom = appearanceSettings.CustomGradients.FirstOrDefault(customGradient => CustomPrefix + customGradient.Id == appearanceSettings.Preset);
                if (custom != null)
                {
                    appearanceSettings.Accent = new AccentGradient(custom.From, custom.To, custom.Angle);
                    return;
                }
            }
            else if (appearanceSettings.Preset != null && Presets.TryGetValue(appearanceSettings.Preset, out var preset))
            {
                appearanceSettings.Accent = preset;
                return;
            }

            appearanceSettings.Preset = "axo";
            appearanceSettings.Accent = Presets["axo"];
        }

        public async Task<double> MinContrastWithWhite(AccentGradient accent) =>
            Math.Min(await ContrastWithWhite(accent.From), await ContrastWithWhite(accent.To));

        public async Task<bool> HasEnoughContrast(AccentGradient accent) => await MinContrastWithWhite(accent) >= 4.5;

        public async Task<double> ContrastWithWhite(string hex)
        {
            var luminance = await relativeLuminance(hex);
            return 1.05 / (luminance + 0.05);
        }

        private async Task<double> relativeLuminance(string hex)
        {
            var value = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber);
            Task<double> Channel(int channelValue)
            {
                var scaled = channelValue / 255.0;
                return Task.FromResult(scaled <= 0.03928 ? scaled / 12.92 : Math.Pow((scaled + 0.055) / 1.055, 2.4));
            }
            return 0.2126 * await Channel((value >> 16) & 0xFF) + 0.7152 * await Channel((value >> 8) & 0xFF) + 0.0722 * await Channel(value & 0xFF);
        }

        [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
        private partial Regex hexColor();
    }
}
