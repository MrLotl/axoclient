using System.Text.RegularExpressions;
using AxoClient.Game.Contract;

namespace AxoClient.Game
{
    public partial class GameVersionHelper : IGameVersionHelper
    {
        public Task<bool> IsSafeVersion(string? version)
        {
            return Task.FromResult(version is { Length: > 0 and <= 60 } && safeVersion().IsMatch(version));
        }

        public Task<(int Major, int Minor, int Patch)?> Parse(string version)
        {
            var parts = version.Split('.');
            if (parts.Length is < 2 or > 3 || !parts.All(part => part.All(char.IsAsciiDigit) && part.Length > 0))
            {
                return Task.FromResult<(int Major, int Minor, int Patch)?>(null);
            }
            return Task.FromResult<(int Major, int Minor, int Patch)?>((int.Parse(parts[0]), int.Parse(parts[1]), parts.Length == 3 ? int.Parse(parts[2]) : 0));
        }

        public async Task<int> Compare(string firstVersion, string secondVersion)
        {
            var firstParsed = await Parse(firstVersion);
            var secondParsed = await Parse(secondVersion);
            if (firstParsed == null || secondParsed == null)
            {
                return string.CompareOrdinal(firstVersion, secondVersion);
            }
            return firstParsed.Value.CompareTo(secondParsed.Value);
        }

        public async Task<int> RequiredJava(string mcVersion)
        {
            var parsed = await Parse(mcVersion);
            if (parsed == null)
            {
                return 21;
            }
            var (major, minor, patch) = parsed.Value;
            if (major >= 26)
            {
                return 25;
            }
            if (minor > 20 || (minor == 20 && patch >= 5))
            {
                return 21;
            }
            if (minor >= 18)
            {
                return 17;
            }
            return minor == 17 ? 16 : 8;
        }

        public Task<string> NeoForgeVersionId(string minecraftVersion, string loaderVersion)
        {
            if (minecraftVersion == NeoForgeLoader.LegacyMinecraft)
            {
                return Task.FromResult($"{minecraftVersion}-forge-{loaderVersion}");
            }
            return Task.FromResult($"neoforge-{loaderVersion}");
        }

        [GeneratedRegex(@"^[A-Za-z0-9._+\-]+$")]
        private partial Regex safeVersion();
    }
}
