namespace AxoClient.Common
{
    public interface IDirectoryHelper
    {
        Task<long> Size(string directory);
    }
}
