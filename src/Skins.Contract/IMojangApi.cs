using AxoClient.DataModel.Skins;

namespace AxoClient.Skins.Contract
{
    public interface IMojangApi
    {
        Task<MojangProfile> GetOwnProfile(CancellationToken cancellationToken);

        Task<MojangProfile> UploadSkin(byte[] png, SkinModel model, CancellationToken cancellationToken);

        Task<MojangProfile> SetCape(string? capeId, CancellationToken cancellationToken);

        Task<PlayerTextures?> GetTextures(string uuid, CancellationToken cancellationToken);

        Task<(string Uuid, string Name)?> LookUp(string name, CancellationToken cancellationToken);

        Task<byte[]> DownloadTexture(string url, CancellationToken cancellationToken);
    }
}
