using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>Spieler melden; für Admins: Meldungen, Sperren und Protokoll.</summary>
    public sealed class ModerationService : IModerationService
    {
        private readonly IOnlineClient _client;
        private readonly IUuidHelper _uuidHelper;
        private readonly ITextHelper _textHelper;

        public ModerationService(IOnlineClient client, IUuidHelper uuidHelper, ITextHelper textHelper)
        {
            _client = client;
            _uuidHelper = uuidHelper;
            _textHelper = textHelper;
        }

        public Task Report(string uuid, string kind, string? text, CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Post, "/reports", new { uuid = _uuidHelper.RequireUuid(uuid), kind, text = clean(text, 500) }, cancellationToken);

        public async Task<IReadOnlyList<PlayerReport>> Reports(CancellationToken cancellationToken) =>
            await _client.Send<List<PlayerReport>>(HttpMethod.Get, "/admin/reports", cancellationToken: cancellationToken) ?? [];

        public Task CloseReport(string id, CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Delete, $"/admin/reports/{_uuidHelper.RequireUuid(id)}", cancellationToken: cancellationToken);

        public async Task<IReadOnlyList<BanEntry>> Bans(CancellationToken cancellationToken) =>
            await _client.Send<List<BanEntry>>(HttpMethod.Get, "/admin/bans", cancellationToken: cancellationToken) ?? [];

        public Task Ban(string uuid, string? reason, int? days, CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Put, $"/admin/bans/{_uuidHelper.RequireUuid(uuid)}", new { reason = clean(reason, 200), days }, cancellationToken);

        public Task Unban(string uuid, CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Delete, $"/admin/bans/{_uuidHelper.RequireUuid(uuid)}", cancellationToken: cancellationToken);

        public async Task<IReadOnlyList<AdminLogEntry>> Log(CancellationToken cancellationToken) =>
            await _client.Send<List<AdminLogEntry>>(HttpMethod.Get, "/admin/log", cancellationToken: cancellationToken) ?? [];

        private string? clean(string? text, int maxLength) =>
            text == null || _textHelper.Clean(text, maxLength) is not { Length: > 0 } cleaned ? null : cleaned;
    }
}
