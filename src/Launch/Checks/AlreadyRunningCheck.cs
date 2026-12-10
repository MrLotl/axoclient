using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.Instances.Contract;

namespace AxoClient.Launch.Checks
{
    public sealed class AlreadyRunningCheck : LaunchCheck
    {
        private readonly IProcessRunner _processes;
        private readonly IInstanceManager _instances;

        public AlreadyRunningCheck(IProcessRunner processes, IInstanceManager instances)
        {
            _processes = processes;
            _instances = instances;
        }

        public override string Id => "running";
        public override LaunchPhase Phase => LaunchPhase.Environment;

        public override async Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken)
        {
            IReadOnlyList<CheckResult> result = await _processes.Get(await _instances.ProcessKey(context.Instance.Id)) == null
                ? [await Ok()]
                : [new CheckResult(Id, Severity.Warning, new TextRef("pipeline.running.warning"),
                    [new CheckAction("switch", new TextRef("pipeline.action.switchToGame"), (_, _) =>
                        throw new LaunchAbortedException("switch"), true)], CanSilence: false)];
            return result;
        }
    }
}
