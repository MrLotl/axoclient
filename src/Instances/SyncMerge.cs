using AxoClient.DataModel.Settings;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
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

        public Task<string?> CategoryOf(string key) =>
            Task.FromResult(key.StartsWith("key_", StringComparison.Ordinal) ? "keybinds"
            : key.StartsWith("soundCategory_", StringComparison.Ordinal) || key is "soundDevice" or "directionalAudio" or "musicFrequency" ? "sound"
            : key is "resourcePacks" or "incompatibleResourcePacks" ? "resourcepacks"
            : _video.Contains(key) ? "video"
            : _controls.Contains(key) ? "controls"
            : _interface.Contains(key) ? "interface"
            : null);

        public async Task<bool> IsShared(string key, SyncSettings settings) => (await CategoryOf(key)) switch
        {
            "keybinds" => settings.Keybinds,
            "sound" => settings.Sound,
            "video" => settings.Video,
            "controls" => settings.Controls,
            "interface" => settings.Interface,
            "resourcepacks" => settings.ResourcePacks,
            _ => false
        };

        public Task<List<KeyValuePair<string, string>>> ParseOptions(string text) =>
            Task.FromResult(text.Split('\n')
                .Select(line => line.TrimEnd('\r'))
                .Where(line => line.IndexOf(':') > 0)
                .Select(line => new KeyValuePair<string, string>(line[..line.IndexOf(':')], line[(line.IndexOf(':') + 1)..]))
                .ToList());

        public async Task<string> ApplyOptions(string? instanceText, IReadOnlyDictionary<string, string> profile, string? profileVersion, SyncSettings settings)
        {
            var shared = await profile.ToAsyncEnumerable().Where(async (KeyValuePair<string, string> entry, CancellationToken _) => await IsShared(entry.Key, settings)).ToDictionaryAsync(entry => entry.Key, entry => entry.Value);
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

        public async Task<bool> CaptureOptions(IReadOnlyDictionary<string, string> instance, IReadOnlyDictionary<string, string>? atStart,
            Dictionary<string, string> profile, SyncSettings settings)
        {
            var changed = false;
            foreach (var (key, value) in instance)
            {
                if (!await IsShared(key, settings))
                {
                    continue;
                }

                var changedInGame = atStart != null && (!atStart.TryGetValue(key, out var before) || before != value);
                if ((changedInGame || !profile.ContainsKey(key)) && (!profile.TryGetValue(key, out var current) || current != value))
                {
                    profile[key] = value;
                    changed = true;
                }
            }
            return changed;
        }

        public async Task<List<(string Name, string Address)>> ApplyServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)> instance)
        {
            var result = profile.ToList();
            var known = await profile.ToAsyncEnumerable().Select(async ((string Name, string Address) server, CancellationToken _) => await normalize(server.Address)).ToHashSetAsync();
            result.AddRange(await instance.ToAsyncEnumerable().Where(async ((string Name, string Address) server, CancellationToken _) => known.Add(await normalize(server.Address))).ToListAsync());
            return result;
        }

        public async Task<List<(string Name, string Address)>> CaptureServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)>? atStart, IReadOnlyList<(string Name, string Address)> instance)
        {
            if (atStart == null)
            {
                return await ApplyServers(instance, profile);
            }

            var before = new Dictionary<string, string>();
            foreach (var server in atStart)
            {
                before.Add(await normalize(server.Address), server.Name);
            }

            var now = new Dictionary<string, string>();
            foreach (var server in instance)
            {
                now.Add(await normalize(server.Address), server.Name);
            }
            var result = new List<(string Name, string Address)>();
            foreach (var server in profile)
            {
                var key = await normalize(server.Address);
                if (before.ContainsKey(key) && !now.ContainsKey(key))
                {
                    continue;
                }

                result.Add(now.TryGetValue(key, out var name) && before.TryGetValue(key, out var oldName) && name != oldName ? (name, server.Address) : server);
            }
            var inResult = await result.ToAsyncEnumerable().Select(async ((string Name, string Address) server, CancellationToken _) => await normalize(server.Address)).ToHashSetAsync();
            result.AddRange(await instance.ToAsyncEnumerable().Where(async ((string Name, string Address) server, CancellationToken _) => !before.ContainsKey(await normalize(server.Address)) && inResult.Add(await normalize(server.Address))).ToListAsync());
            return result;
        }

        private Task<string> normalize(string address) => Task.FromResult(address.Trim().ToLowerInvariant());
    }
}
