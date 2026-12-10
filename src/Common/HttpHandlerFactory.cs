using System.Net;

namespace AxoClient.Common
{
    public class HttpHandlerFactory : IHttpHandlerFactory
    {
        public HttpMessageHandler Create()
        {
            return new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectTimeout = TimeSpan.FromSeconds(10),
                AllowAutoRedirect = false
            };
        }
    }
}
