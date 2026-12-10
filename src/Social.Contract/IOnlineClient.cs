using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IOnlineClient
    {
        string BaseUrl { get; set; }

        bool Available { get; }

        bool UpdateRequired { get; }

        bool CanUse { get; }

        Task<T?> Send<T>(HttpMethod method, string path, object? body = null, CancellationToken cancellationToken = default);

        Task Send(HttpMethod method, string path, object? body = null, CancellationToken cancellationToken = default);

        Task<HttpResponseMessage> SendRaw(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken,
        bool allowAnonymous = false);

        Task<string> Register(CancellationToken cancellationToken);

        Task<PlayerCertificate> Certificate(CancellationToken cancellationToken);

        Task<string> Token(CancellationToken cancellationToken);

        Task ForgetToken();

        bool Banned { get; }

        Task SignOutDevice(string uuid, CancellationToken cancellationToken);
    }
}
