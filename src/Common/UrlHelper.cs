namespace AxoClient.Common
{
    public class UrlHelper : IUrlHelper
    {
        public string? SafeUrl(string? url)
        {
            if (url != null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            {
                return url;
            }
            return null;
        }
    }
}
