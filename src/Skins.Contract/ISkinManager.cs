using AxoClient.DataModel.Skins;

namespace AxoClient.Skins.Contract
{
    public interface ISkinManager
    {
        Task<IReadOnlyList<SkinView>> List(CancellationToken cancellationToken = default);

        string? FilePath(string id);

        Task<SkinView> Add(byte[] png, string name, SkinModel model, SkinOrigin? origin = null, CancellationToken cancellationToken = default);

        Task<SkinView> AdoptFromPlayer(string playerName, CancellationToken cancellationToken);

        Task Update(string id, string? name, SkinModel? model, byte[]? newPng, CancellationToken cancellationToken);

        Task Remove(string id, CancellationToken cancellationToken);

        Task<MojangProfile> Apply(string id, CancellationToken cancellationToken);

        Task CacheOwnSkin(MojangProfile profile, CancellationToken cancellationToken);

        Task<byte[]?> PlayerSkin(string uuid, CancellationToken cancellationToken);
    }
}
