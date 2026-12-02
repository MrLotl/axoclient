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

        /// <summary>Zwei-Faktor-Bestätigung für Admin-Aktionen: eingerichtet, freigeschaltet bis, gesperrt bis.</summary>
        Task<TotpStatus> TotpStatus(CancellationToken cancellationToken);

        /// <summary>Neues Geheimnis für die Authenticator-App; gilt erst nach dem ersten richtigen Code.</summary>
        Task<TotpSetup> TotpSetup(CancellationToken cancellationToken);

        /// <summary>Code prüfen: bestätigt die Einrichtung bzw. schaltet Admin-Aktionen auf diesem Gerät eine Weile frei.</summary>
        Task<TotpStatus> TotpVerify(string code, CancellationToken cancellationToken);

        /// <summary>Freigabe auf diesem Gerät sofort beenden.</summary>
        Task TotpEnd(CancellationToken cancellationToken);

        /// <summary>Nur Besitzer: Zwei-Faktor eines Admins zurücksetzen (z. B. Handy verloren).</summary>
        Task TotpReset(string uuid, CancellationToken cancellationToken);
    }
}
