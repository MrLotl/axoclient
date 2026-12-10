namespace AxoClient.DataModel.Social
{
    public sealed record SealResult(ChatEnvelope Envelope, IReadOnlyList<string> WithoutKeys);
}
