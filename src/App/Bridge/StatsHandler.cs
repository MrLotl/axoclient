using AxoClient.App.Bridge.Requests;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Integrations.Contract;

namespace AxoClient.App.Bridge
{
    public class StatsHandler : BridgeHandler
    {
        private readonly IPlaytimeStats _playtime;
        private readonly IPerformanceTracker _performance;
        private readonly IPerformanceProfiles _profiles;

        public StatsHandler(
            IPlaytimeStats playtime,
            IPerformanceTracker performance,
            IPerformanceProfiles profiles,
            IAppLog appLog,
            ITextHelper textHelper)
            : base(appLog, textHelper)
        {
            _playtime = playtime;
            _performance = performance;
            _profiles = profiles;
        }

        public override void Register(MessageRouter router, MainWindow window)
        {
            router.On("stats.playtime", async cancellationToken => await _playtime.Overview(cancellationToken));

            router.On<IdData>("performance.get", async (request, cancellationToken) =>
            {
                var id = TextHelper.RequireId(request.Id);
                var log = await _performance.Load(id, cancellationToken);
                return new { advice = await _profiles.Advice(id, cancellationToken), sessions = log.Sessions, modSets = log.ModSets };
            });
            router.On<ProfileData>("performance.apply", async (request, cancellationToken) =>
                await _profiles.Apply(TextHelper.RequireId(request.Id), request.Profile, cancellationToken));
        }
    }
}
