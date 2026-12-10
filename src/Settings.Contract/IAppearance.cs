using AxoClient.DataModel.Settings;

namespace AxoClient.Settings.Contract
{
    public interface IAppearance
    {
        IReadOnlyDictionary<string, AccentGradient> Presets { get; }

        Task<bool> IsColor(string? value);

        Task Validate(AppearanceSettings appearanceSettings);

        Task<double> MinContrastWithWhite(AccentGradient accent);

        Task<bool> HasEnoughContrast(AccentGradient accent);

        Task<double> ContrastWithWhite(string hex);
    }
}
