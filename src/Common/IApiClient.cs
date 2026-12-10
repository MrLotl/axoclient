using System.Net.Http.Headers;

namespace AxoClient.Common
{
    public interface IApiClient
    {
        HttpClient Http { get; }

        Task<T> GetJson<T>(string url, TimeSpan? cacheFor = null, CancellationToken cancellationToken = default,
        Func<HttpRequestMessage, Task>? configure = null);

        Task<string> GetString(string url, TimeSpan? cacheFor = null, CancellationToken cancellationToken = default,
        Func<HttpRequestMessage, Task>? configure = null);

        Task<TResponse?> PostJson<TResponse>(string url, object body, CancellationToken cancellationToken = default,
        Func<HttpRequestMessage, Task>? configure = null);

        Task<HttpResponseMessage> Send(Func<Task<HttpRequestMessage>> createRequest, CancellationToken cancellationToken,
        Func<HttpRequestMessage, Task>? configure = null, HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead);

        Task EnsureSuccess(HttpResponseMessage response, CancellationToken cancellationToken);

        Task<AuthenticationHeaderValue> Bearer(string token);
    }
}
