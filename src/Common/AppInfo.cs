using System.Reflection;

namespace AxoClient.Common
{
    public class AppInfo : IAppInfo
    {
        public const string Name = "AxoClient";

        public const string Repository = "https://github.com/MrLotl/AxoClient";

        public string ServiceUrl { get; } =
            (Environment.GetEnvironmentVariable("AXOCLIENT_API") is { Length: > 0 } url && Uri.TryCreate(url, UriKind.Absolute, out _)
                ? url
                : "https://mclauncher-badge.bernhardtfinn0.workers.dev").TrimEnd('/');

        public const bool CurseForgeEnabled = false;

        public string Version { get; } =
            typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
            ?? "0.0.0";

        public string ShortVersion
        {
            get
            {
                var core = Version.Split('-')[0].Split('.');
                return core.Length >= 2 ? $"{core[0]}.{core[1]}" : Version;
            }
        }
    }
}
