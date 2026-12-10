using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IModerationManager
    {
        Task Report(string uuid, string kind, string? text, CancellationToken cancellationToken);

        Task<IReadOnlyList<PlayerReport>> Reports(CancellationToken cancellationToken);

        Task CloseReport(string id, CancellationToken cancellationToken);

        Task<IReadOnlyList<BanEntry>> Bans(CancellationToken cancellationToken);

        Task Ban(string uuid, string? reason, int? days, CancellationToken cancellationToken);

        Task Unban(string uuid, CancellationToken cancellationToken);

        Task<IReadOnlyList<AdminLogEntry>> Log(CancellationToken cancellationToken);

        Task<TotpStatus> TotpStatus(CancellationToken cancellationToken);

        Task<TotpSetup> TotpSetup(CancellationToken cancellationToken);

        Task<TotpStatus> TotpVerify(string code, CancellationToken cancellationToken);

        Task TotpEnd(CancellationToken cancellationToken);

        Task TotpReset(string uuid, CancellationToken cancellationToken);
    }
}
