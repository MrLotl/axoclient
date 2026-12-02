using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>Spricht mit dem Dienst; das GitHub-Token liegt dort als Secret, nie auf diesem PC.</summary>
    public sealed partial class ReleaseAdmin : IReleaseAdmin
    {
        private readonly IOnlineClient _client;

        public ReleaseAdmin(IOnlineClient client)
        {
            _client = client;
        }

        public async Task<ReleaseState> State(CancellationToken cancellationToken) =>
            await _client.Send<ReleaseState>(HttpMethod.Get, "/admin/release", cancellationToken: cancellationToken)
            ?? throw new AxoException("service.error");

        public Task Publish(string version, string channel, CancellationToken cancellationToken) =>
            channel is "stable" or "beta"
                ? _client.Send(HttpMethod.Post, "/admin/release", new { version = requireVersion(version), channel }, cancellationToken)
                : throw new AxoException("errors.invalidInput");

        public Task Promote(string version, CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Post, "/admin/release/promote", new { version = requireVersion(version) }, cancellationToken);

        private string requireVersion(string version) =>
            versionPattern().IsMatch(version.Trim()) ? version.Trim() : throw new AxoException("service.invalid_version");

        [GeneratedRegex(@"^\d{1,4}\.\d{1,4}\.\d{1,4}$")]
        private partial Regex versionPattern();
    }
}
