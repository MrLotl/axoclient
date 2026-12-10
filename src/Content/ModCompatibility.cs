using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.Launch.Contract;

namespace AxoClient.Content
{
    public class ModCompatibility : IModCompatibility
    {
        private readonly IVersionRange _versionRange;

        public ModCompatibility(IVersionRange versionRange)
        {
            _versionRange = versionRange;
        }

        public Task<bool> LoaderFits(List<string> modLoaders, LoaderType loader, string minecraftVersion)
        {
            return Task.FromResult(loader switch
            {
                LoaderType.Quilt => modLoaders.Any(modLoader => modLoader is "quilt" or "fabric"),
                LoaderType.Fabric => modLoaders.Contains("fabric"),
                LoaderType.Forge => modLoaders.Contains("forge"),
                LoaderType.NeoForge => modLoaders.Contains("neoforge")
                                       || (modLoaders.Contains("forge") && _versionRange.Satisfies(minecraftVersion, "<1.20.5", unknown: false)),
                _ => true
            });
        }

        public async Task<bool> ModFits(ModMetadata meta, LoaderType loader, string minecraftVersion)
        {
            return (meta.Loaders.Count == 0 || await LoaderFits(meta.Loaders, loader, minecraftVersion))
                   && (meta.MinecraftRange is not { } range || await _versionRange.SatisfiesLoosely(minecraftVersion, range));
        }
    }
}
