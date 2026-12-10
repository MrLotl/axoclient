namespace AxoClient.Game.Contract
{
    public interface IPanoramaManager
    {
        byte[]? Get(string version, int face = 0);

        Task<byte[]?> Fetch(string version, int face = 0, CancellationToken cancellationToken = default);

        bool IsValidVersion(string version);
    }
}
