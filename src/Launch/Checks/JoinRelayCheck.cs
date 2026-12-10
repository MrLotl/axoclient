using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Checks
{
    public sealed class JoinRelayCheck : LaunchCheck
    {
        private readonly IContentManager _content;
        private readonly IAppLog _appLog;
        internal const string E4mcProject = "qANg5Jrr";

        private readonly HashSet<string> _unavailable = [];

        public JoinRelayCheck(IContentManager content, IAppLog appLog)
        {
            _content = content;
            _appLog = appLog;
        }

        public override string Id => "joinRelay";
        public override LaunchPhase Phase => LaunchPhase.Content;

        public override async Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken)
        {
            var wanted = context.Settings.Integrations.FriendJoinRelay
                         && context.Instance.Loader.Type is LoaderType.Fabric or LoaderType.Quilt or LoaderType.NeoForge or LoaderType.Forge
                         && !context.Content.Mods.Any(mod => mod.ProjectId == E4mcProject)
                         && !await isUnavailable(context);
            IReadOnlyList<CheckResult> results = wanted
                ? [new CheckResult(Id, Severity.AutoFix, new TextRef("pipeline.relay.install"),
                    [new CheckAction("install", new TextRef("pipeline.action.install"), install, true)])]
                : [await Ok()];
            return results;
        }

        private Task<string> keyOf(LaunchContext context) => Task.FromResult(context.Instance.Minecraft.Version + "/" + context.Instance.Loader.Type);

        private async Task<bool> isUnavailable(LaunchContext context)
        {
            var key = await keyOf(context);
            lock (_unavailable)
            {
                return _unavailable.Contains(key);
            }
        }

        private async Task install(LaunchContext context, JobContext job)
        {
            try
            {
                await _content.Install(context.Instance.Id, ContentType.Mod, new InstallRequest("modrinth", E4mcProject), job, ignoreModLock: true);
                context.Content = await _content.Sync(context.Instance.Id, job.Token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _appLog.Warn($"e4mc konnte nicht installiert werden: {exception.Message}");
                context.Hints.Add(new TextRef("pipeline.relay.unavailable"));
                var key = await keyOf(context);
                lock (_unavailable)
                {
                    _unavailable.Add(key);
                }
            }
        }
    }
}
