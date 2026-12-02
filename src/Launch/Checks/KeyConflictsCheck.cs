using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.Instances.Contract;

namespace AxoClient.Launch.Checks
{
    /// <summary>Tastenkonflikte halten den Start nicht auf; nach dem Start erscheint ein Hinweis, wo man sie löst.</summary>
    public sealed class KeyConflictsCheck : LaunchCheck
    {
        private readonly IKeybindConflicts _conflicts;

        public KeyConflictsCheck(IKeybindConflicts conflicts)
        {
            _conflicts = conflicts;
        }

        public override string Id => "keyConflicts";
        public override LaunchPhase Phase => LaunchPhase.Content;

        public override Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken)
        {
            var count = _conflicts.Find(context.Instance.Id).Count;
            if (count > 0)
            {
                context.Hints.Add(new TextRef("pipeline.keyConflicts", ("count", count)));
            }
            return Task.FromResult<IReadOnlyList<CheckResult>>([Ok()]);
        }
    }
}
