using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Contract
{
    public interface ILaunchCheck
    {
        string Id { get; }
        LaunchPhase Phase { get; }

        Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken);
    }
}
