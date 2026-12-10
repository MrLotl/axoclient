using System.IO.Abstractions;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace AxoClient.Common
{
    public sealed class ApiClient : IApiClient
    {
        private readonly IFileSystem _fs;
        private readonly string _cacheDir;
        private readonly ITextHelper _textHelper;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;
        private readonly ILogRedactor _logRedactor;
        public const string UserAgent = "AxoClient/1.0 (github.com/MrLotl)";
        private const int MaxAttempts = 4;

        private readonly TimeProvider _time;

        public ApiClient(
            HttpMessageHandler handler,
            IFileSystem fileSystem,
            string cacheDirectory,
            ITextHelper textHelper,
            IJsonHelper jsonHelper,
            IAppLog appLog,
            ILogRedactor logRedactor,
            TimeProvider? time = null)
        {
            _fs = fileSystem;
            _cacheDir = cacheDirectory;
            _textHelper = textHelper;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
            _logRedactor = logRedactor;
            _time = time ?? TimeProvider.System;
            Http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
            Http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        }

        public HttpClient Http { get; }

        internal bool NoRetryDelay { get; set; }

        public async Task<T> GetJson<T>(string url, TimeSpan? cacheFor = null, CancellationToken cancellationToken = default,
            Func<HttpRequestMessage, Task>? configure = null)
        {
            var text = await GetString(url, cacheFor, cancellationToken, configure);
            return JsonSerializer.Deserialize<T>(text, _jsonHelper.Options)
                   ?? throw new AxoException("errors.badResponse", new() { ["host"] = new Uri(url).Host });
        }

        public async Task<string> GetString(string url, TimeSpan? cacheFor = null, CancellationToken cancellationToken = default,
            Func<HttpRequestMessage, Task>? configure = null)
        {
            var cacheFile = cacheFor.HasValue ? await getCacheFile(url) : null;
            if (cacheFile != null && _fs.File.Exists(cacheFile)
                                  && _time.GetUtcNow() - _fs.File.GetLastWriteTimeUtc(cacheFile) < cacheFor!.Value)
            {
                return await _fs.File.ReadAllTextAsync(cacheFile, cancellationToken);
            }

            try
            {
                using var response = await Send(() => Task.FromResult(new HttpRequestMessage(HttpMethod.Get, url)), cancellationToken, configure);
                await EnsureSuccess(response, cancellationToken);
                var text = await response.Content.ReadAsStringAsync(cancellationToken);
                if (cacheFile != null)
                {
                    _fs.Directory.CreateDirectory(_cacheDir);
                    await _fs.File.WriteAllTextAsync(cacheFile, text, cancellationToken);
                }
                return text;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                if (cacheFile != null && _fs.File.Exists(cacheFile))
                {
                    _appLog.Warn($"{new Uri(url).Host} nicht erreichbar, nutze Cache");
                    return await _fs.File.ReadAllTextAsync(cacheFile, cancellationToken);
                }
                throw;
            }
        }

        public async Task<TResponse?> PostJson<TResponse>(string url, object body, CancellationToken cancellationToken = default,
            Func<HttpRequestMessage, Task>? configure = null)
        {
            var json = JsonSerializer.Serialize(body, _jsonHelper.Compact);
            using var response = await Send(() => Task.FromResult(new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            }), cancellationToken, configure);
            await EnsureSuccess(response, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            return string.IsNullOrWhiteSpace(text) ? default : JsonSerializer.Deserialize<TResponse>(text, _jsonHelper.Options);
        }

        public async Task<HttpResponseMessage> Send(Func<Task<HttpRequestMessage>> createRequest, CancellationToken cancellationToken,
            Func<HttpRequestMessage, Task>? configure = null, HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
        {
            for (var attempt = 1; ; attempt++)
            {
                var request = await createRequest();
                await requireHttps(request.RequestUri!);
                await (configure?.Invoke(request)??Task.CompletedTask);

                HttpResponseMessage response;
                try
                {
                    response = await sendFollowingRedirects(request, completion, cancellationToken);
                }
                catch (HttpRequestException) when (attempt < MaxAttempts)
                {
                    await delay(TimeSpan.FromSeconds(attempt), cancellationToken);
                    continue;
                }

                if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable
                    && attempt < MaxAttempts)
                {
                    var wait = response.Headers.RetryAfter?.Delta
                               ?? (response.Headers.RetryAfter?.Date is { } date ? date - _time.GetUtcNow() : (TimeSpan?)null)
                               ?? TimeSpan.FromSeconds(2 * attempt);
                    response.Dispose();
                    await delay(wait > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : wait, cancellationToken);
                    continue;
                }
                return response;
            }
        }

        private async Task<HttpResponseMessage> sendFollowingRedirects(HttpRequestMessage request,
            HttpCompletionOption completion, CancellationToken cancellationToken)
        {
            for (var hops = 0; hops < 8; hops++)
            {
                var response = await Http.SendAsync(request, completion, cancellationToken);
                if ((int)response.StatusCode is < 300 or >= 400 || response.Headers.Location is not { } location)
                {
                    return response;
                }

                var next = location.IsAbsoluteUri ? location : new Uri(request.RequestUri!, location);
                await requireHttps(next);
                response.Dispose();
                var follow = new HttpRequestMessage(request.Method == HttpMethod.Head ? HttpMethod.Head : HttpMethod.Get, next);
                foreach (var header in request.Headers.Where(header => header.Key is not "Authorization" and not "x-api-key"))
                {
                    follow.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }

                request.Dispose();
                request = follow;
            }
            throw new AxoException("errors.tooManyRedirects");
        }

        private Task requireHttps(Uri uri)
        {
            if (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback)
            {
                throw new AxoException("errors.insecureUrl", new() { ["host"] = uri.Host });
            }

            return Task.CompletedTask;
        }

        public async Task EnsureSuccess(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            var host = response.RequestMessage?.RequestUri?.Host ?? "";
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new AxoException("errors.notFound", new() { ["host"] = host });
            }

            var body = response.Content.Headers.ContentLength is < 4096
                ? await response.Content.ReadAsStringAsync(cancellationToken)
                : "";
            throw new HttpRequestException(_logRedactor.Redact($"{host} antwortet mit {(int)response.StatusCode}: {body}"),
                null, response.StatusCode);
        }

        private Task delay(TimeSpan wait, CancellationToken cancellationToken) =>
            NoRetryDelay ? Task.CompletedTask : Task.Delay(wait, cancellationToken);

        private async Task<string> getCacheFile(string url) =>
            _fs.Path.Combine(_cacheDir, (await _textHelper.Sha256Hex(Encoding.UTF8.GetBytes(url)))[..32] + ".json");

        public Task<AuthenticationHeaderValue> Bearer(string token) => Task.FromResult<AuthenticationHeaderValue>(new("Bearer", token));
    }
}
