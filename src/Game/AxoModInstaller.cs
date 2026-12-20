using System.Reflection;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.Game.Contract;

namespace AxoClient.Game
{
    public sealed class AxoModInstaller : IAxoModInstaller
    {
        private readonly Assembly _assembly;
        private readonly ITextHelper _textHelper;
        private readonly IAppInfo _appInfo;
        private readonly IJsonHelper _jsonHelper;
        public const string FilePrefix = "axoclient-";
        private const string ResourcePrefix = "axomod/";
        private readonly AxoModManifest _manifest;

        public AxoModInstaller(ITextHelper textHelper, IAppInfo appInfo, IJsonHelper jsonHelper)
            : this(typeof(AxoModInstaller).Assembly, textHelper, appInfo, jsonHelper)
        {
        }

        internal AxoModInstaller(
            Assembly assembly,
            ITextHelper textHelper,
            IAppInfo appInfo,
            IJsonHelper jsonHelper,
            AxoModManifest? manifest = null)
        {
            _assembly = assembly;
            _textHelper = textHelper;
            _appInfo = appInfo;
            _jsonHelper = jsonHelper;
            _manifest = manifest ?? loadManifest(assembly);
        }

        private AxoModManifest loadManifest(Assembly assembly)
        {
            using var stream = assembly.GetManifestResourceStream(ResourcePrefix + "axomod-versions.json");
            if (stream == null)
            {
                return new AxoModManifest();
            }

            return JsonSerializer.Deserialize<AxoModManifest>(stream, _jsonHelper.Options) ?? new AxoModManifest();
        }

        public Task<AxoModEntry?> Find(string minecraftVersion, LoaderType loader)
        {
            var effective = loader == LoaderType.Quilt ? LoaderType.Fabric : loader;
            return Task.FromResult(_manifest.Entries.FirstOrDefault(zipEntry => zipEntry.Minecraft.Contains(minecraftVersion) && zipEntry.Loaders.Contains(effective)
                                                         && _assembly.GetManifestResourceInfo(ResourcePrefix + zipEntry.File) != null));
        }

        public async Task<bool> IsSupported(string minecraftVersion, LoaderType loader) => await Find(minecraftVersion, loader) != null;

        public IReadOnlyList<string> SupportedMinecraftVersions =>
            _manifest.Entries.Where(zipEntry => _assembly.GetManifestResourceInfo(ResourcePrefix + zipEntry.File) != null)
                .SelectMany(zipEntry => zipEntry.Minecraft).Distinct().ToList();

        public IReadOnlyDictionary<string, string[]> VersionsByLoader =>
            _manifest.Entries.Where(entry => _assembly.GetManifestResourceInfo(ResourcePrefix + entry.File) != null)
                .SelectMany(entry => entry.Loaders.Select(loader => (loader, entry.Minecraft)))
                .GroupBy(item => item.loader.ToString().ToLowerInvariant())
                .ToDictionary(group => group.Key, group => group.SelectMany(item => item.Minecraft).Distinct().ToArray());

        public async Task<byte[]> ReadJar(AxoModEntry entry, CancellationToken cancellationToken)
        {
            await using var stream = _assembly.GetManifestResourceStream(ResourcePrefix + entry.File)
                                     ?? throw new AxoException("axomod.missing");
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();
            if (entry.Sha256 is { Length: > 0 } expected
                && !Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new AxoException("axomod.missing");
            }

            return bytes;
        }

        public Task<bool> IsCurrent(AxoModEntry entry, string path)
        {
            if (!File.Exists(path))
            {
                return Task.FromResult(false);
            }

            var expected = entry.Sha256;
            if (expected is not { Length: > 0 })
            {
                using var embedded = _assembly.GetManifestResourceStream(ResourcePrefix + entry.File);
                if (embedded == null)
                {
                    return Task.FromResult(true);
                }

                expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(embedded));
            }
            using var stream = File.OpenRead(path);
            return Task.FromResult(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase));
        }

        public async Task<ContentEntry?> Sync(string modsDirectory, string minecraftVersion, LoaderType loader, bool enabled,
            CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(modsDirectory);
            var entry = enabled ? await Find(minecraftVersion, loader) : null;
            foreach (var old in Directory.EnumerateFiles(modsDirectory, FilePrefix + "*"))
            {
                if (entry == null || !Path.GetFileName(old).Equals(entry.File, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(old);
                }
            }

            if (entry == null)
            {
                return null;
            }

            var bytes = await ReadJar(entry, cancellationToken);
            var target = Path.Combine(modsDirectory, entry.File);
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(bytes)).ToLowerInvariant();
            if (!File.Exists(target) || !(await _textHelper.Sha1Hex(new MemoryStream(await File.ReadAllBytesAsync(target, cancellationToken)))).Equals(hash))
            {
                await File.WriteAllBytesAsync(target, bytes, cancellationToken);
            }

            var file = new FileInfo(target);
            return new ContentEntry
            {
                File = entry.File,
                Name = "AxoClient",
                Version = _appInfo.Version,
                Source = ContentSource.AxoClient,
                Hashes = new ContentHashes(hash, null),
                Size = bytes.Length,
                Modified = file.LastWriteTimeUtc
            };
        }

        public Task<bool> IsAxoModFile(string fileName) => Task.FromResult(fileName.StartsWith(FilePrefix, StringComparison.OrdinalIgnoreCase));
    }
}
