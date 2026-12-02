using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Checks
{
    /// <summary>
    /// „Freunde in Einzelspieler-Welten nachjoinen lassen“: legt e4mc (Modrinth) in Instanzen mit Fabric, Quilt, NeoForge
    /// oder Forge. Gibt es keine passende e4mc-Version, startet das Spiel trotzdem (nur mit Hinweis).
    /// Ist e4mc schon eingetragen – auch deaktiviert –, bleibt die Entscheidung beim Nutzer.
    /// </summary>
    public sealed class JoinRelayCheck : LaunchCheck
    {
        private readonly IContentManager _content;
        private readonly IAppLog _appLog;
        internal const string E4mcProject = "qANg5Jrr";

        // Kombinationen aus Version und Loader, für die es kein e4mc gab: in dieser Sitzung nicht bei jedem Start erneut versuchen
        private readonly HashSet<string> _unavailable = [];

        public JoinRelayCheck(IContentManager content, IAppLog appLog)
        {
            _content = content;
            _appLog = appLog;
        }

        public override string Id => "joinRelay";
        public override LaunchPhase Phase => LaunchPhase.Content;

        public override Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken)
        {
            var wanted = context.Settings.Integrations.FriendJoinRelay
                         && context.Instance.Loader.Type is LoaderType.Fabric or LoaderType.Quilt or LoaderType.NeoForge or LoaderType.Forge
                         && !context.Content.Mods.Any(mod => mod.ProjectId == E4mcProject)
                         && !isUnavailable(context);
            IReadOnlyList<CheckResult> results = wanted
                ? [new CheckResult(Id, Severity.AutoFix, new TextRef("pipeline.relay.install"),
                    [new CheckAction("install", new TextRef("pipeline.action.install"), install, true)])]
                : [Ok()];
            return Task.FromResult(results);
        }

        private string keyOf(LaunchContext context) => context.Instance.Minecraft.Version + "/" + context.Instance.Loader.Type;

        private bool isUnavailable(LaunchContext context)
        {
            lock (_unavailable)
            {
                return _unavailable.Contains(keyOf(context));
            }
        }

        private async Task install(LaunchContext context, JobContext job)
        {
            try
            {
                // e4mc gehört zur Launcher-Funktion "Nachjoinen" und ist vom Mod-Schutz ausgenommen
                await _content.Install(context.Instance.Id, ContentType.Mod, new InstallRequest("modrinth", E4mcProject), job, ignoreModLock: true);
                context.Content = await _content.Sync(context.Instance.Id, job.Token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Ohne e4mc startet das Spiel trotzdem – nur das Nachjoinen in Einzelspieler-Welten fehlt.
                _appLog.Warn($"e4mc konnte nicht installiert werden: {exception.Message}");
                context.Hints.Add(new TextRef("pipeline.relay.unavailable"));
                lock (_unavailable)
                {
                    _unavailable.Add(keyOf(context));
                }
            }
        }
    }
}
