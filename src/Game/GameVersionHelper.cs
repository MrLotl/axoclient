using System.Text.RegularExpressions;
using AxoClient.Game.Contract;

namespace AxoClient.Game
{
    public partial class GameVersionHelper : IGameVersionHelper
    {
        public bool IsSafeVersion(string? version)
        {
            return version is { Length: > 0 and <= 60 } && safeVersion().IsMatch(version);
        }

        public (int Major, int Minor, int Patch)? Parse(string version)
        {
            var parts = version.Split('.');
            if (parts.Length is < 2 or > 3 || !parts.All(part => part.All(char.IsAsciiDigit) && part.Length > 0))
            {
                return null;
            }
            return (int.Parse(parts[0]), int.Parse(parts[1]), parts.Length == 3 ? int.Parse(parts[2]) : 0);
        }

        public int Compare(string firstVersion, string secondVersion)
        {
            var firstParsed = Parse(firstVersion);
            var secondParsed = Parse(secondVersion);
            if (firstParsed == null || secondParsed == null)
            {
                return string.CompareOrdinal(firstVersion, secondVersion);
            }
            return firstParsed.Value.CompareTo(secondParsed.Value);
        }

        public int RequiredJava(string mcVersion)
        {
            var parsed = Parse(mcVersion);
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

        public string NeoForgeVersionId(string minecraftVersion, string loaderVersion)
        {
            if (minecraftVersion == NeoForgeLoader.LegacyMinecraft)
            {
                return $"{minecraftVersion}-forge-{loaderVersion}";
            }
            return $"neoforge-{loaderVersion}";
        }

        [GeneratedRegex(@"^[A-Za-z0-9._+\-]+$")]
        private partial Regex safeVersion();
    }
}
