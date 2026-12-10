using System.Text.Json.Serialization;

namespace AxoClient.DataModel.Social
{
    public sealed record ChatEnvelopeKey(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("n")] string N,
        [property: JsonPropertyName("w")] string W);
}
