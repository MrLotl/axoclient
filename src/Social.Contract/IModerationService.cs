using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>Spieler melden; für Admins: Meldungen, Sperren und Protokoll. Rollen prüft immer der Dienst.</summary>
    public interface IModerationService
    {
        Task Report(string uuid, string kind, string? text, CancellationToken cancellationToken);

        Task<IReadOnlyList<PlayerReport>> Reports(CancellationToken cancellationToken);

        Task CloseReport(string id, CancellationToken cancellationToken);

        Task<IReadOnlyList<BanEntry>> Bans(CancellationToken cancellationToken);

        Task Ban(string uuid, string? reason, int? days, CancellationToken cancellationToken);

        Task Unban(string uuid, CancellationToken cancellationToken);

        Task<IReadOnlyList<AdminLogEntry>> Log(CancellationToken cancellationToken);
    }
}
