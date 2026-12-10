using System.Text.Json.Serialization;

namespace AxoClient.DataModel.Social
{
    public sealed record ChatEnvelope(
        [property: JsonPropertyName("v")] int V,
        [property: JsonPropertyName("e")] string E,
        [property: JsonPropertyName("n")] string N,
        [property: JsonPropertyName("c")] string C,
        [property: JsonPropertyName("k")] List<ChatEnvelopeKey> K);
}
