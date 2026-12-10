namespace AxoClient.DataModel.Launch
{
    public sealed record PromptDecision(PromptChoice Choice, IReadOnlyDictionary<string, string>? Actions = null, IReadOnlyCollection<string>? Silence = null);
}
