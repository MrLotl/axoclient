using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;

namespace AxoClient.Game.Contract
{
    public interface IAxoModInstaller
    {
        Task<AxoModEntry?> Find(string minecraftVersion, LoaderType loader);

        Task<bool> IsSupported(string minecraftVersion, LoaderType loader);

        IReadOnlyList<string> SupportedMinecraftVersions { get; }

        IReadOnlyDictionary<string, string[]> VersionsByLoader { get; }

        Task<byte[]> ReadJar(AxoModEntry entry, CancellationToken cancellationToken);

        Task<bool> IsCurrent(AxoModEntry entry, string path);

        Task<ContentEntry?> Sync(string modsDirectory, string minecraftVersion, LoaderType loader, bool enabled,
        CancellationToken cancellationToken);

        Task<bool> IsAxoModFile(string fileName);
    }
}
