using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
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

        public async Task Publish(string version, string channel, CancellationToken cancellationToken) =>
            await (channel is "stable" or "beta"
                ? _client.Send(HttpMethod.Post, "/admin/release", new { version = await requireVersion(version), channel }, cancellationToken)
                : throw new AxoException("errors.invalidInput"));

        public async Task Promote(string version, CancellationToken cancellationToken) =>
            await _client.Send(HttpMethod.Post, "/admin/release/promote", new { version = await requireVersion(version) }, cancellationToken);

        private Task<string> requireVersion(string version) =>
            Task.FromResult(versionPattern().IsMatch(version.Trim()) ? version.Trim() : throw new AxoException("service.invalid_version"));

        [GeneratedRegex(@"^\d{1,4}\.\d{1,4}\.\d{1,4}$")]
        private partial Regex versionPattern();
    }
}
