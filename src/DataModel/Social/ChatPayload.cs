using System.Text.Json.Serialization;

namespace AxoClient.DataModel.Social
{
    /// <summary>Der verschlüsselte Inhalt: Text, Zeit und Unterschrift des Absenders mit Kennung seines Geräteschlüssels.</summary>
    public sealed record ChatPayload(
        [property: JsonPropertyName("t")] string Text,
        [property: JsonPropertyName("ts")] long Timestamp,
        [property: JsonPropertyName("kid")] string Kid,
        [property: JsonPropertyName("s")] string Signature);
}
