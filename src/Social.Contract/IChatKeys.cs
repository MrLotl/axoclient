using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>
    /// Chat-Schlüssel: die eigenen dieses Geräts (erzeugen, sicher speichern, beim Dienst hinterlegen) und die geprüften
    /// öffentlichen Schlüssel anderer Spieler.
    /// </summary>
    public interface IChatKeys
    {
        /// <summary>Hinterlegt die Schlüssel dieses Geräts beim Dienst, falls noch nicht für das aktuelle Token geschehen.</summary>
        Task EnsureUploaded(CancellationToken cancellationToken);

        /// <summary>
        /// Geprüfte Schlüssel eines Spielers (Mojang hat seinen Spieler-Schlüssel unterschrieben, der die Geräteschlüssel).
        /// Ungeprüfte fallen weg. Mit <paramref name="refresh"/> wird nicht der Zwischenspeicher genutzt.
        /// </summary>
        Task<IReadOnlyList<DeviceKey>> KeysOf(string uuid, bool refresh, CancellationToken cancellationToken);

        /// <summary>Geprüfte Schlüssel aller Mitglieder der eigenen Gruppe, immer frisch vom Dienst.</summary>
        Task<IReadOnlyDictionary<string, IReadOnlyList<DeviceKey>>> PartyKeys(CancellationToken cancellationToken);
    }
}
