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
        private readonly IChatManager _chat;
        private readonly IUuidHelper _uuidHelper;
        private readonly ITextHelper _textHelper;
        private readonly IAppLog _appLog;
        private readonly IQrCodeHelper _qrCodes;

        public ModerationService(IOnlineClient client, IChatManager chat, IUuidHelper uuidHelper, ITextHelper textHelper, IQrCodeHelper qrCodes,
            IAppLog appLog)
        {
            _qrCodes = qrCodes;
            _client = client;
            _chat = chat;
            _uuidHelper = uuidHelper;
            _textHelper = textHelper;
            _appLog = appLog;
        }

        /// <summary>
        /// Bei Nachrichten legt der Launcher die letzten entschlüsselt bei (der Dienst kann sie nicht lesen). Der Dienst nimmt
        /// nur auf, was der Absender nachweislich unterschrieben hat.
        /// </summary>
        public async Task Report(string uuid, string kind, string? text, CancellationToken cancellationToken)
        {
            uuid = _uuidHelper.RequireUuid(uuid);
            IReadOnlyList<object> messages = [];
            if (kind == "chat")
            {
                try
                {
                    messages = await _chat.Evidence(uuid, cancellationToken);
                }
                catch (AxoException exception)
                {
                    // Z. B. nicht mehr befreundet: die Meldung geht trotzdem raus, nur ohne Verlauf
                    _appLog.Info($"Verlauf für die Meldung nicht verfügbar: {exception.Message}");
                }
            }
            await _client.Send(HttpMethod.Post, "/reports", new { uuid, kind, text = clean(text, 500), messages }, cancellationToken);
        }

        public async Task<TotpStatus> TotpStatus(CancellationToken cancellationToken) =>
            await _client.Send<TotpStatus>(HttpMethod.Get, "/admin/totp", cancellationToken: cancellationToken) ?? throw new AxoException("service.error");

        public async Task<TotpSetup> TotpSetup(CancellationToken cancellationToken)
        {
            var setup = await _client.Send<TotpSetup>(HttpMethod.Post, "/admin/totp", new { }, cancellationToken) ?? throw new AxoException("service.error");
            return setup with { Qr = _qrCodes.Svg(setup.Uri) };
        }

        public async Task<TotpStatus> TotpVerify(string code, CancellationToken cancellationToken)
        {
            var digits = new string(code.Where(char.IsAsciiDigit).ToArray());
            if (digits.Length != 6)
            {
                throw new AxoException("service.totp_invalid");
            }

            await _client.Send(HttpMethod.Post, "/admin/totp/verify", new { code = digits }, cancellationToken);
            return await TotpStatus(cancellationToken);
        }

        public Task TotpEnd(CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Delete, "/admin/totp/session", cancellationToken: cancellationToken);

        public Task TotpReset(string uuid, CancellationToken cancellationToken) =>
            _client.Send(HttpMethod.Delete, $"/admin/totp/{_uuidHelper.RequireUuid(uuid)}", cancellationToken: cancellationToken);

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
