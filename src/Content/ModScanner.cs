using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;

namespace AxoClient.Content
{
    /// <summary>
    /// Statische Prüfung von Mod-Jars, ohne etwas auszuführen. Gesucht wird in Klassen und kleinen Dateien nach
    /// Zeichenketten, wie sie Token- und Passwortdiebe brauchen: Discord-Webhooks und Telegram-Bots zum Abschicken,
    /// Pfade zu Browser-, Discord- und Launcher-Anmeldedaten, Krypto-Wallets, Autostart-Einträge, dazu die bekannten
    /// Adressen von Fractureiser. Eingebettete Jars (Jar-in-Jar) werden mitgeprüft, ausführbare Dateien im Archiv gemeldet.
    ///
    /// Ergebnisse liegen je SHA-1 in <c>cache/modscan.json</c>; ändert sich die Regelversion, wird neu geprüft.
    /// </summary>
    public sealed class ModScanner : IModScanner
    {
        private const int RulesVersion = 1;
        private const long MaxEntryBytes = 8 * 1024 * 1024;
        private const int MaxDepth = 2;

        // Einzelne Merkmale, die schon allein typisch für Schadsoftware sind
        private readonly (string Needle, string Code)[] _severe =
        [
            ("discord.com/api/webhooks", "webhook"),
            ("discordapp.com/api/webhooks", "webhook"),
            ("api.telegram.org/bot", "telegram"),
            ("Microsoft\\Windows\\Start Menu\\Programs\\Startup", "autostart"),
            ("Software\\Microsoft\\Windows\\CurrentVersion\\Run", "autostart"),
            ("wallet.dat", "wallets"),
            ("exodus.wallet", "wallets"),
            ("Electrum\\wallets", "wallets"),
            ("launcher_accounts.json", "launcherAccounts"),
            ("microsoft_accounts.json", "launcherAccounts"),
            ("libWebGL64", "fractureiser"),
            ("85.217.144.130", "fractureiser"),
            ("107.189.3.101", "fractureiser"),
            ("files-8ie.pages.dev", "fractureiser")
        ];

        // Merkmale, die erst zusammen auffallen: (Code, alle diese Zeichenketten in derselben Datei)
        private readonly (string Code, string[] Needles)[] _combined =
        [
            ("browserData", ["Login Data", "User Data"]),
            ("browserKey", ["Local State", "encrypted_key"]),
            ("discordToken", ["discord", "Local Storage", "leveldb"]),
            ("launcherAccounts", [".lunarclient", "accounts.json"]),
            ("launcherAccounts", [".feather", "accounts.json"])
        ];

        private readonly string[] _executables = [".exe", ".bat", ".cmd", ".ps1", ".vbs", ".scr", ".msi"];

        private readonly AppPaths _paths;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;
        private readonly SemaphoreSlim _cacheLock = new(1, 1);
        private Dictionary<string, List<ModScanFinding>>? _cache;

        public ModScanner(AppPaths paths, IJsonHelper jsonHelper, IAppLog appLog)
        {
            _paths = paths;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
        }

        private string cacheFile => Path.Combine(_paths.Cache, "modscan.json");

        public async Task<IReadOnlyList<ModScanFinding>> Scan(string path, string? sha1, CancellationToken cancellationToken)
        {
            if (sha1 == null)
            {
                await using var stream = File.OpenRead(path);
                sha1 = Convert.ToHexStringLower(await SHA1.HashDataAsync(stream, cancellationToken));
            }
            var cache = await loadCache(cancellationToken);
            lock (cache)
            {
                if (cache.TryGetValue(sha1, out var known))
                {
                    return known;
                }
            }

            var findings = await Task.Run(() => ScanFile(path), cancellationToken);
            lock (cache)
            {
                cache[sha1] = [.. findings];
            }
            await saveCache(cancellationToken);
            return findings;
        }

        /// <summary>Eine Jar-Datei prüfen, ohne Zwischenspeicher.</summary>
        internal IReadOnlyList<ModScanFinding> ScanFile(string path)
        {
            var findings = new List<ModScanFinding>();
            try
            {
                using var archive = ZipFile.OpenRead(path);
                scanArchive(archive, "", 0, findings);
            }
            catch (InvalidDataException)
            {
                // Kein gültiges Archiv: Minecraft lädt es ohnehin nicht
            }
            return findings.DistinctBy(finding => finding.Code).ToList();
        }

        private void scanArchive(ZipArchive archive, string prefix, int depth, List<ModScanFinding> findings)
        {
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName;
                if (name.EndsWith('/') || entry.Length > MaxEntryBytes)
                {
                    continue;
                }

                if (_executables.Any(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
                {
                    findings.Add(new ModScanFinding("executable", false, prefix + name));
                    continue;
                }

                if (name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                {
                    if (depth < MaxDepth)
                    {
                        try
                        {
                            using var buffer = new MemoryStream();
                            using (var stream = entry.Open())
                            {
                                stream.CopyTo(buffer);
                            }
                            buffer.Position = 0;
                            using var nested = new ZipArchive(buffer, ZipArchiveMode.Read);
                            scanArchive(nested, prefix + name + "!/", depth + 1, findings);
                        }
                        catch (InvalidDataException)
                        {
                        }
                    }
                    continue;
                }

                if (!isScanned(name))
                {
                    continue;
                }

                byte[] bytes;
                using (var stream = entry.Open())
                using (var buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    bytes = buffer.ToArray();
                }
                findings.AddRange(ScanBytes(bytes, prefix + name));
            }
        }

        /// <summary>Klassen und Textdateien; Bilder, Klänge und Modelle nicht.</summary>
        private bool isScanned(string name)
        {
            var extension = Path.GetExtension(name).ToLowerInvariant();
            return extension is ".class" or "" or ".txt" or ".json" or ".properties" or ".cfg" or ".bin" or ".dat" or ".js" or ".kts";
        }

        /// <summary>Zeichenketten in Klassen stehen als (modifiziertes) UTF-8 im Konstantenpool, für ASCII also unverändert.</summary>
        internal List<ModScanFinding> ScanBytes(byte[] bytes, string where)
        {
            var findings = new List<ModScanFinding>();
            foreach (var (needle, code) in _severe)
            {
                if (contains(bytes, needle))
                {
                    findings.Add(new ModScanFinding(code, true, where));
                }
            }
            foreach (var (code, needles) in _combined)
            {
                if (needles.All(needle => contains(bytes, needle)))
                {
                    findings.Add(new ModScanFinding(code, true, where));
                }
            }
            return findings;
        }

        private bool contains(ReadOnlySpan<byte> haystack, string needle)
        {
            Span<byte> buffer = stackalloc byte[Encoding.UTF8.GetMaxByteCount(needle.Length)];
            var length = Encoding.UTF8.GetBytes(needle, buffer);
            if (haystack.IndexOf(buffer[..length]) >= 0)
            {
                return true;
            }

            // Dieselbe Angabe auch mit "/" statt "\"
            if (!needle.Contains('\\'))
            {
                return false;
            }

            length = Encoding.UTF8.GetBytes(needle.Replace('\\', '/'), buffer);
            return haystack.IndexOf(buffer[..length]) >= 0;
        }

        public IReadOnlyList<string> SystemIndicators()
        {
            // Bekannte Spuren von Fractureiser (2023): Stufe 2 legt sich unter falschem Namen ab und startet mit dem System
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] candidates =
            [
                Path.Combine(local, "Microsoft Edge", "libWebGL64.jar"),
                Path.Combine(home, ".config", ".data", "lib.jar"),
                Path.Combine(home, ".config", "systemd", "user", "systemd-utility.service")
            ];
            return candidates.Where(File.Exists).ToList();
        }

        private async Task<Dictionary<string, List<ModScanFinding>>> loadCache(CancellationToken cancellationToken)
        {
            if (_cache != null)
            {
                return _cache;
            }

            await _cacheLock.WaitAsync(cancellationToken);
            try
            {
                if (_cache == null)
                {
                    try
                    {
                        var stored = File.Exists(cacheFile) ? _jsonHelper.Deserialize<CacheDocument>(await File.ReadAllTextAsync(cacheFile, cancellationToken)) : null;
                        _cache = stored?.Version == RulesVersion ? stored.Files : [];
                    }
                    catch (Exception exception) when (exception is JsonException or IOException)
                    {
                        _appLog.Info($"Prüfergebnisse nicht lesbar, es wird neu geprüft: {exception.Message}");
                        _cache = [];
                    }
                }
                return _cache;
            }
            finally
            {
                _cacheLock.Release();
            }
        }

        private async Task saveCache(CancellationToken cancellationToken)
        {
            await _cacheLock.WaitAsync(cancellationToken);
            try
            {
                string text;
                lock (_cache!)
                {
                    text = _jsonHelper.Serialize(new CacheDocument { Version = RulesVersion, Files = _cache }, false);
                }
                Directory.CreateDirectory(_paths.Cache);
                await File.WriteAllTextAsync(cacheFile + ".tmp", text, cancellationToken);
                File.Move(cacheFile + ".tmp", cacheFile, overwrite: true);
            }
            catch (IOException exception)
            {
                _appLog.Info($"Prüfergebnisse nicht gespeichert: {exception.Message}");
            }
            finally
            {
                _cacheLock.Release();
            }
        }

        private sealed class CacheDocument
        {
            public int Version { get; set; }
            public Dictionary<string, List<ModScanFinding>> Files { get; set; } = [];
        }
    }
}
