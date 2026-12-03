using AxoClient.App.Bridge.Requests;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Integrations.Contract;

namespace AxoClient.App.Bridge
{
    /// <summary>Nachrichten der UI zu Statistik, Leistung und letztem funktionierenden Stand.</summary>
    public class StatsHandler : BridgeHandler
    {
        private readonly IPlaytimeStats _playtime;
        private readonly IPerformanceTracker _performance;
        private readonly IPerformanceProfiles _profiles;
        private readonly IWorkingStates _workingStates;
        private readonly IJobManager _jobs;

        public StatsHandler(
            IPlaytimeStats playtime,
            IPerformanceTracker performance,
            IPerformanceProfiles profiles,
            IWorkingStates workingStates,
            IJobManager jobs,
            IAppLog appLog,
            ITextHelper textHelper)
            : base(appLog, textHelper)
        {
            _playtime = playtime;
            _performance = performance;
            _profiles = profiles;
            _workingStates = workingStates;
            _jobs = jobs;
        }

        public override void Register(MessageRouter router, MainWindow window)
        {
            router.On("stats.playtime", async cancellationToken => await _playtime.Overview(cancellationToken));

            // Leistungsprofile der Instanz und gemessene Bildrate der letzten Sitzungen
            router.On<IdData>("performance.get", async (request, cancellationToken) =>
            {
                var id = TextHelper.RequireId(request.Id);
                var log = await _performance.Load(id, cancellationToken);
                return new { advice = await _profiles.Advice(id, cancellationToken), sessions = log.Sessions, modSets = log.ModSets };
            });
            router.On<ProfileData>("performance.apply", async (request, cancellationToken) =>
                await _profiles.Apply(TextHelper.RequireId(request.Id), request.Profile, cancellationToken));

            router.On<IdData>("working.info", async (request, cancellationToken) =>
                await _workingStates.Info(TextHelper.RequireId(request.Id), cancellationToken));
            router.On<IdData>("working.restore", async (request, _) =>
            {
                await _jobs.Run("working.restore", new TextRef("working.restoring"), job => _workingStates.Restore(request.Id, job), request.Id);
                return null;
            });
            router.On<IdData>("working.undo", async (request, _) =>
            {
                await _jobs.Run("working.restore", new TextRef("working.restoring"), job => _workingStates.Undo(request.Id, job), request.Id);
                return null;
            });
        }
    }
}
