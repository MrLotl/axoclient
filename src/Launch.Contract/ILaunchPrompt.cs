using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Contract
{
    public interface ILaunchPrompt
    {
        Task<PromptDecision> Ask(string launchId, string instanceId, LaunchPhase phase, IReadOnlyList<IssueView> issues,
            CancellationToken cancellationToken);
    }
}
