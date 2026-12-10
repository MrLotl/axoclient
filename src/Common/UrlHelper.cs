namespace AxoClient.Common
{
    public class UrlHelper : IUrlHelper
    {
        public Task<string?> SafeUrl(string? url)
        {
            if (url != null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            {
                return Task.FromResult<string?>(url);
            }
            return Task.FromResult<string?>(null);
        }
    }
}
