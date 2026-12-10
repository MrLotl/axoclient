using System.IO.Compression;
using System.Text.Json;
using AxoClient.Common;

namespace AxoClient.App.Overlay
{
    public class McFontLoader
    {
        private readonly IAppLog _appLog;

        public McFontLoader(IAppLog appLog)
        {
            _appLog = appLog;
        }

        public Task<McFont?> Load(string jarPath)
        {
            try
            {
                using var zip = ZipFile.OpenRead(jarPath);
                var font = new McFont(zip);
                return Task.FromResult(font.IsEmpty ? null : font);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
            {
                _appLog.Warn("Minecraft-Schrift für das private Overlay nicht lesbar: " + jarPath, exception);
                return Task.FromResult<McFont?>(null);
            }
        }
    }
}
