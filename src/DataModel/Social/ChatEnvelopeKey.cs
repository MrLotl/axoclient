using System.Text.Json.Serialization;

namespace AxoClient.DataModel.Social
{
    /// <summary>Inhaltsschlüssel für ein Gerät: Kennung des Geräteschlüssels, Nonce, verschlüsselter Schlüssel.</summary>
    public sealed record ChatEnvelopeKey(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("n")] string N,
        [property: JsonPropertyName("w")] string W);
}
