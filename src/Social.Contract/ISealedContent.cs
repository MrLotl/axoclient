using System.Text.Json;
using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>
    /// Ende-zu-Ende verschlüsselte Inhalte für bestimmte Spieler: Pakete im Postfach, geteilte Instanzen, Nachrichten.
    /// Lesen können nur die Geräte dieser Spieler und die eigenen. Der Kanal bindet den Inhalt an seinen Ort, die
    /// Unterschrift an den Absender.
    /// </summary>
    public interface ISealedContent
    {
        /// <summary>Verschlüsselt für alle aktiven, geprüften Geräte der <paramref name="uuids"/> und für die eigenen.</summary>
        Task<SealResult> Seal(string channel, string text, IReadOnlyCollection<string> uuids, CancellationToken cancellationToken);

        /// <summary>Entschlüsselt für dieses Gerät und prüft die Unterschrift von <paramref name="sender"/>.</summary>
        Task<OpenedContent> Open(JsonElement envelope, string channel, string sender, CancellationToken cancellationToken);
    }
}
