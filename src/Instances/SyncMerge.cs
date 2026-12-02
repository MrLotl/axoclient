using AxoClient.DataModel.Settings;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
    /// <summary>Reine Abgleich-Logik für geteilte Einstellungen: welche Schlüssel wohin gehören und wie Änderungen zusammenfinden.</summary>
    public sealed class SyncMerge : ISyncMerge
    {
        private readonly HashSet<string> _video =
        [
            "renderDistance", "simulationDistance", "graphicsMode", "maxFps", "fov", "gamma", "guiScale", "particles", "ao",
            "biomeBlendRadius", "entityDistanceScaling", "renderClouds", "enableVsync", "fullscreen", "mipmapLevels", "entityShadows",
            "fovEffectScale", "screenEffectScale", "cloudRange", "menuBackgroundBlurriness", "bobView", "prioritizeChunkUpdates",
            "darknessEffectScale", "glintSpeed", "glintStrength", "fullscreenResolution", "inactivityFpsLimit", "showAutosaveIndicator"
        ];

        private readonly HashSet<string> _controls =
        [
            "mouseSensitivity", "invertYMouse", "autoJump", "toggleCrouch", "toggleSprint", "mainHand", "attackIndicator",
            "rawMouseInput", "discrete_mouse_scroll", "mouseWheelSensitivity", "touchscreen", "operatorItemsTab", "sprintWindow"
        ];

        private readonly HashSet<string> _interface =
        [
            "lang", "chatOpacity", "chatScale", "chatWidth", "chatHeightFocused", "chatHeightUnfocused", "chatColors", "chatLinks",
            "chatLinksPrompt", "chatLineSpacing", "chatDelay", "textBackgroundOpacity", "backgroundForChatOnly", "narrator", "showSubtitles",
            "darkMojangStudiosBackground", "damageTiltStrength", "highContrast", "highContrastBlockOutline", "hideLightningFlashes",
            "notificationDisplayTime", "panoramaScrollSpeed", "forceUnicodeFont", "japaneseGlyphVariants", "reducedDebugInfo",
            "advancedItemTooltips", "heldItemTooltips", "showNowPlayingToast", "hideSplashTexts", "onlyShowSecureChat"
        ];

        public string? CategoryOf(string key) =>
            key.StartsWith("key_", StringComparison.Ordinal) ? "keybinds"
            : key.StartsWith("soundCategory_", StringComparison.Ordinal) || key is "soundDevice" or "directionalAudio" or "musicFrequency" ? "sound"
            : key is "resourcePacks" or "incompatibleResourcePacks" ? "resourcepacks"
            : _video.Contains(key) ? "video"
            : _controls.Contains(key) ? "controls"
            : _interface.Contains(key) ? "interface"
            : null;

        public bool IsShared(string key, SyncSettings settings) => CategoryOf(key) switch
        {
            "keybinds" => settings.Keybinds,
            "sound" => settings.Sound,
            "video" => settings.Video,
            "controls" => settings.Controls,
            "interface" => settings.Interface,
            "resourcepacks" => settings.ResourcePacks,
            _ => false
        };

        public List<KeyValuePair<string, string>> ParseOptions(string text) =>
            text.Split('\n')
                .Select(line => line.TrimEnd('\r'))
                .Where(line => line.IndexOf(':') > 0)
                .Select(line => new KeyValuePair<string, string>(line[..line.IndexOf(':')], line[(line.IndexOf(':') + 1)..]))
                .ToList();

        public string ApplyOptions(string? instanceText, IReadOnlyDictionary<string, string> profile, string? profileVersion, SyncSettings settings)
        {
            var shared = profile.Where(entry => IsShared(entry.Key, settings)).ToDictionary(entry => entry.Key, entry => entry.Value);
            if (instanceText == null)
            {
                var fresh = new List<string>();
                if (profileVersion != null)
                {
                    fresh.Add("version:" + profileVersion);
                }
                fresh.AddRange(shared.Select(entry => entry.Key + ":" + entry.Value));
                return string.Join('\n', fresh) + "\n";
            }

            var lines = instanceText.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
            var seen = new HashSet<string>();
            for (var i = 0; i < lines.Count; i++)
            {
                var colon = lines[i].IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }

                var key = lines[i][..colon];
                if (shared.TryGetValue(key, out var value))
                {
                    lines[i] = key + ":" + value;
                    seen.Add(key);
                }
            }
            while (lines.Count > 0 && lines[^1].Length == 0)
            {
                lines.RemoveAt(lines.Count - 1);
            }
            lines.AddRange(shared.Where(entry => !seen.Contains(entry.Key)).Select(entry => entry.Key + ":" + entry.Value));
            return string.Join('\n', lines) + "\n";
        }

        public bool CaptureOptions(IReadOnlyDictionary<string, string> instance, IReadOnlyDictionary<string, string>? atStart,
            Dictionary<string, string> profile, SyncSettings settings)
        {
            var changed = false;
            foreach (var (key, value) in instance)
            {
                if (!IsShared(key, settings))
                {
                    continue;
                }

                // Im Spiel geändert, oder ein Schlüssel, den das Profil noch nicht kennt (erstes Mal, neue Mod)
                var changedInGame = atStart != null && (!atStart.TryGetValue(key, out var before) || before != value);
                if ((changedInGame || !profile.ContainsKey(key)) && (!profile.TryGetValue(key, out var current) || current != value))
                {
                    profile[key] = value;
                    changed = true;
                }
            }
            return changed;
        }

        public List<(string Name, string Address)> ApplyServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)> instance)
        {
            var result = profile.ToList();
            var known = profile.Select(server => normalize(server.Address)).ToHashSet();
            result.AddRange(instance.Where(server => known.Add(normalize(server.Address))));
            return result;
        }

        public List<(string Name, string Address)> CaptureServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)>? atStart, IReadOnlyList<(string Name, string Address)> instance)
        {
            if (atStart == null)
            {
                return ApplyServers(instance, profile);
            }

            var before = atStart.ToDictionary(server => normalize(server.Address), server => server.Name);
            var now = instance.ToDictionary(server => normalize(server.Address), server => server.Name);
            var result = new List<(string Name, string Address)>();
            foreach (var server in profile)
            {
                var key = normalize(server.Address);
                // Im Spiel gelöscht
                if (before.ContainsKey(key) && !now.ContainsKey(key))
                {
                    continue;
                }

                // Im Spiel umbenannt
                result.Add(now.TryGetValue(key, out var name) && before.TryGetValue(key, out var oldName) && name != oldName ? (name, server.Address) : server);
            }
            var inResult = result.Select(server => normalize(server.Address)).ToHashSet();
            // Im Spiel hinzugefügt, an der Stelle, die sie in der Instanz haben (ans Ende, wenn unklar)
            result.AddRange(instance.Where(server => !before.ContainsKey(normalize(server.Address)) && inResult.Add(normalize(server.Address))));
            return result;
        }

        private string normalize(string address) => address.Trim().ToLowerInvariant();
    }
}
