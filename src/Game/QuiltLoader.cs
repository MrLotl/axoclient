using AxoClient.Common;
using AxoClient.DataModel.Game;
using AxoClient.Game.Contract;

namespace AxoClient.Game
{
    public sealed class QuiltLoader : MetaProfileLoader
    {
        public QuiltLoader(IApiClient api, ILoaderNames loaderNames, IGameVersionHelper gameVersionHelper)
            : base(api, loaderNames, gameVersionHelper)
        {
        }

        public override LoaderType Type => LoaderType.Quilt;
        protected override string MetaUrl => "https://meta.quiltmc.org/v3/versions/loader";
        protected override string ProfilePrefix => "quilt-loader";

        protected override Task<string?> PickRecommended(string minecraftVersion, List<(string Version, bool Stable)> versions) =>
            Task.FromResult<string?>(versions.FirstOrDefault(version => !version.Version.Contains('-')).Version ?? versions.FirstOrDefault().Version);
    }
}
