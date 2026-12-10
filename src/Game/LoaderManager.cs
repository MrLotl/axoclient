using AxoClient.Common;
using AxoClient.DataModel.Game;
using AxoClient.Game.Contract;

namespace AxoClient.Game
{
    public sealed partial class LoaderManager : ILoaderManager
    {
        private readonly ILoaderNames _loaderNames;
        private readonly IGameVersionHelper _gameVersionHelper;
        private readonly Dictionary<LoaderType, ILoaderInstaller> _installers;

        public LoaderManager(
            IEnumerable<ILoaderInstaller> installers,
            ILoaderNames loaderNames,
            IGameVersionHelper gameVersionHelper)
        {
            _loaderNames = loaderNames;
            _gameVersionHelper = gameVersionHelper;
            _installers = installers.ToDictionary(installer => installer.Type);
        }

        public Task<ILoaderInstaller?> For(LoaderType type) => Task.FromResult(_installers.GetValueOrDefault(type));

        public async Task<IReadOnlyList<LoaderVersionInfo>> ListVersions(LoaderType type, string minecraftVersion, CancellationToken cancellationToken) =>
            await ((await For(type))?.ListVersions(minecraftVersion, cancellationToken) ?? Task.FromResult<IReadOnlyList<LoaderVersionInfo>>([]));

        public async Task<string?> ResolveVersion(LoaderType type, string minecraftVersion, string? wanted, CancellationToken cancellationToken)
        {
            if (type == LoaderType.Vanilla)
            {
                return null;
            }

            if (await _gameVersionHelper.IsSafeVersion(wanted))
            {
                return wanted;
            }

            var versions = await ListVersions(type, minecraftVersion, cancellationToken);
            return (versions.FirstOrDefault(version => version.Recommended) ?? versions.FirstOrDefault(version => version.Stable) ?? versions.FirstOrDefault())?.Version
                   ?? throw new AxoException("game.loaderUnsupported",
                       new() { ["loader"] = await _loaderNames.Display(type), ["version"] = minecraftVersion });
        }
    }
}
