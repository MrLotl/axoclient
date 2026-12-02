using System.Text.Json.Serialization;

namespace AxoClient.DataModel.Social
{
    /// <summary>
    /// Ende-zu-Ende verschlüsselter Inhalt, so wie der Dienst ihn speichert: Einmal-Schlüssel (<c>E</c>), Nonce (<c>N</c>),
    /// Inhalt mit AES-256-GCM (<c>C</c>) und je Gerät der verschlüsselte Inhaltsschlüssel (<c>K</c>).
    /// </summary>
    public sealed record ChatEnvelope(
        [property: JsonPropertyName("v")] int V,
        [property: JsonPropertyName("e")] string E,
        [property: JsonPropertyName("n")] string N,
        [property: JsonPropertyName("c")] string C,
        [property: JsonPropertyName("k")] List<ChatEnvelopeKey> K);
}
