using AxoClient.DataModel.Launch;

namespace AxoClient.App.Bridge.Requests
{
    public sealed record LaunchData(string Id, string? World, string? Server);

    public sealed record RunningJoinData(string Address, string? Name = null, string? InstanceId = null);

    public sealed record PromptIdData(string PromptId);

    public sealed record ResolveData(string PromptId, PromptChoice Choice, Dictionary<string, string>? Actions, List<string>? Silence);
}
