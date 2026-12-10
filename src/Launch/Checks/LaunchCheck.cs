using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Launch;
using AxoClient.Launch.Contract;

namespace AxoClient.Launch.Checks
{
    public abstract class LaunchCheck : ILaunchCheck
    {
        public abstract string Id { get; }
        public abstract LaunchPhase Phase { get; }

        public abstract Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken);

        protected Task<CheckResult> Ok()
        {
            return Task.FromResult(new CheckResult(Id, Severity.Ok, new TextRef("pipeline.ok"), []));
        }

        protected Task<CheckAction> DisableAction(IContentManager content, ContentType type, string file)
        {
            return Task.FromResult(new CheckAction("disable", new TextRef("pipeline.action.disableMod"),
                (context, job) => content.SetEnabled(context.Instance.Id, type, file, false, job.Token)));
        }

        protected CheckAction DisableNamedAction(IContentManager content, string id, ContentEntry mod, bool primary)
        {
            return new CheckAction(id, new TextRef("pipeline.action.disableNamed", ("name", mod.Name)),
                (context, job) => content.SetEnabled(context.Instance.Id, ContentType.Mod, mod.File, false, job.Token), primary);
        }
    }
}
