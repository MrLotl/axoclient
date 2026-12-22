using AxoClient.DataModel.Settings;

namespace AxoClient.Settings.Contract
{
    public interface IAppearance
    {
        IReadOnlyDictionary<string, AccentGradient> Presets { get; }

        bool IsColor(string? value);

        void Validate(AppearanceSettings appearanceSettings);

        double MinContrastWithWhite(AccentGradient accent);

        bool HasEnoughContrast(AccentGradient accent);

        double ContrastWithWhite(string hex);
    }
}
