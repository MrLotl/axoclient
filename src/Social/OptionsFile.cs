using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    public class OptionsFile : IOptionsFile
    {
        private readonly string[] _allowedPrefixes =
        [
            "key_", "soundCategory_", "modelPart_", "mouseSensitivity", "fov", "gamma", "renderDistance", "simulationDistance",
            "guiScale", "particles", "maxFps", "graphicsMode", "ao", "biomeBlendRadius", "entityDistanceScaling", "renderClouds",
            "chatOpacity", "chatScale", "chatWidth", "chatHeightFocused", "chatHeightUnfocused", "autoJump", "toggleCrouch", "toggleSprint",
            "invertYMouse", "bobView", "enableVsync", "fullscreen", "showSubtitles", "narrator", "lang", "darkMojangStudiosBackground",
            "entityShadows", "fovEffectScale", "screenEffectScale", "damageTiltStrength", "mainHand", "attackIndicator", "chatColors",
            "chatLinks", "reducedDebugInfo", "mipmapLevels", "cloudRange", "menuBackgroundBlurriness"
        ];

        public Task<string> Filter(string text) =>
            Task.FromResult(string.Join('\n', text.Split('\n').Select(part => part.TrimEnd('\r'))
                .Where(line => line.IndexOf(':') is > 0 and var colon && _allowedPrefixes.Any(allowedPrefix => line[..colon].StartsWith(allowedPrefix, StringComparison.Ordinal))
                            && line.Length < 200 && !line.Contains('\\') && !line.Contains('/'))
                .Take(400)));
    }
}
