namespace AxoClient.Common
{
    public interface IUrlHelper
    {
        Task<string?> SafeUrl(string? url);
    }
}
