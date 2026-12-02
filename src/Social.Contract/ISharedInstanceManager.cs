using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>
    /// Geteilte Instanzen: der Host hinterlegt sie beim Dienst, Freunde abonnieren sie. Für alle gilt derselbe Stand; er
    /// ändert sich nur, wenn der Host eine neue Fassung veröffentlicht.
    /// </summary>
    public interface ISharedInstanceManager
    {
        /// <summary>Alle geteilten Instanzen mit der eigenen Instanz dazu.</summary>
        Task<IReadOnlyList<SharedPackView>> List(CancellationToken cancellationToken);

        /// <summary>Als Host: weicht die Instanz von der veröffentlichten Fassung ab?</summary>
        Task<bool> HasChanges(string instanceId, CancellationToken cancellationToken);

        /// <summary>Instanz erstmals teilen oder als Host eine neue Fassung veröffentlichen.</summary>
        Task Publish(string instanceId, string? note, CancellationToken cancellationToken);

        Task Invite(string packId, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken);

        /// <summary>Als Host jemanden entfernen, oder als Abonnent das eigene Abo beenden bzw. ablehnen (die Instanz bleibt).</summary>
        Task RemoveMember(string packId, string uuid, CancellationToken cancellationToken);

        /// <summary>Als Host nicht mehr teilen.</summary>
        Task Unshare(string packId, CancellationToken cancellationToken);

        /// <summary>Aktuelle Fassung entschlüsselt (nur was der Host nachweislich unterschrieben hat), z. B. für die Vorschau.</summary>
        Task<SharedPackContent> Content(string packId, CancellationToken cancellationToken);

        /// <summary>Abonnieren: legt die Instanz an. Gibt ihre ID zurück.</summary>
        Task<string> Subscribe(string packId, CancellationToken cancellationToken);

        /// <summary>Neue Fassung des Hosts in die eigene Instanz übernehmen.</summary>
        Task Update(string packId, CancellationToken cancellationToken);

        /// <summary>Vor dem Start: läuft gerade eine Übernahme oder steht eine aus, erst fertig machen. Fehler halten den Start nicht auf.</summary>
        Task EnsureCurrent(string instanceId, CancellationToken cancellationToken);
    }
}
