using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;

namespace AxoClient.Content
{
    public sealed class ConfigFileStore : IConfigFileStore
    {
        public const long MaxFileBytes = 2 * 1024 * 1024;
        private const int KeptBackups = 10;

        private readonly IPathGuard _pathGuard;
        private readonly IAppLog _appLog;

        public ConfigFileStore(IPathGuard pathGuard, IAppLog appLog)
        {
            _pathGuard = pathGuard;
            _appLog = appLog;
        }

        public async Task<ModConfigDocument> Read(ConfigFile file)
        {
            var info = new FileInfo(file.FullPath);
            if (!info.Exists)
            {
                throw new AxoException("errors.notFound");
            }

            if (info.Length > MaxFileBytes)
            {
                throw new AxoException("modConfig.errors.tooLarge");
            }

            var bytes = await File.ReadAllBytesAsync(file.FullPath);
            var text = new UTF8Encoding(false).GetString(bytes);
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                text = text[1..];
            }

            return new ModConfigDocument(file.Path, file.Format, text, versionOf(bytes), info.LastWriteTimeUtc);
        }

        public async Task<ModConfigDocument> Save(ConfigFile file, string text, string version)
        {
            if (!File.Exists(file.FullPath))
            {
                throw new AxoException("errors.notFound");
            }

            var current = await File.ReadAllBytesAsync(file.FullPath);
            if (versionOf(current) != version)
            {
                throw new AxoException("modConfig.errors.changed");
            }

            var hasBom = current.Length >= 3 && current[0] == 0xEF && current[1] == 0xBB && current[2] == 0xBF;
            var bytes = new UTF8Encoding(hasBom).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();
            if (bytes.LongLength > MaxFileBytes)
            {
                throw new AxoException("modConfig.errors.tooLarge");
            }

            if (file.Format == "json")
            {
                validateJson(text);
            }

            if (!bytes.AsSpan().SequenceEqual(current))
            {
                await backup(file, current);
                await replace(file, bytes);
            }

            return await Read(file);
        }

        public Task<IReadOnlyList<ModConfigBackup>> Backups(ConfigFile file)
        {
            if (!Directory.Exists(file.BackupDirectory))
            {
                return Task.FromResult<IReadOnlyList<ModConfigBackup>>([]);
            }

            return Task.FromResult<IReadOnlyList<ModConfigBackup>>(new DirectoryInfo(file.BackupDirectory).EnumerateFiles("*.bak")
                .OrderByDescending(entry => entry.Name, StringComparer.Ordinal)
                .Select(entry => new ModConfigBackup(Path.GetFileNameWithoutExtension(entry.Name), entry.CreationTimeUtc, entry.Length))
                .ToList());
        }

        public async Task<ModConfigDocument> Restore(ConfigFile file, string backupId)
        {
            if (!_pathGuard.IsSafeFileName(backupId + ".bak"))
            {
                throw new AxoException("errors.invalidInput");
            }

            var source = Path.Combine(file.BackupDirectory, backupId + ".bak");
            if (!File.Exists(source))
            {
                throw new AxoException("errors.notFound");
            }

            var restored = await File.ReadAllBytesAsync(source);
            if (File.Exists(file.FullPath))
            {
                await backup(file, await File.ReadAllBytesAsync(file.FullPath));
            }

            await replace(file, restored);
            return await Read(file);
        }

        private static async Task replace(ConfigFile file, byte[] content)
        {
            var temporary = file.FullPath + ".axo-tmp";
            await File.WriteAllBytesAsync(temporary, content);
            File.Move(temporary, file.FullPath, overwrite: true);
        }

        private static string versionOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..16].ToLowerInvariant();

        private static void validateJson(string text)
        {
            try
            {
                using var _ = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            }
            catch (JsonException exception)
            {
                throw new AxoException("modConfig.errors.invalidJson", new() { ["line"] = (exception.LineNumber ?? 0) + 1 });
            }
        }

        private async Task backup(ConfigFile file, byte[] content)
        {
            try
            {
                Directory.CreateDirectory(file.BackupDirectory);
                var name = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".bak";
                await File.WriteAllBytesAsync(Path.Combine(file.BackupDirectory, name), content);
                foreach (var old in new DirectoryInfo(file.BackupDirectory).EnumerateFiles("*.bak").OrderByDescending(entry => entry.Name, StringComparer.Ordinal).Skip(KeptBackups))
                {
                    old.Delete();
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _appLog.Warn("Sicherung der Einstellungsdatei fehlgeschlagen", exception);
                throw new AxoException("modConfig.errors.backupFailed", inner: exception);
            }
        }
    }
}
