using System.Text.Json;
using AxoClient.App.Bridge.Requests;
using AxoClient.Common;
using AxoClient.DataModel.Launch;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Servers.Contract;
using AxoClient.Settings.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.App.Bridge
{
    public class LaunchHandler : BridgeHandler
    {
        private readonly ISettingsManager _settings;
        private readonly IGameLauncher _games;
        private readonly LaunchPromptBridge _prompt;
        private readonly IJobManager _jobs;
        private readonly ICrashActions _crashActions;
        private readonly IProcessRunner _processes;
        private readonly ILocalServerManager _localServers;
        private readonly IServerPing _serverPing;
        private readonly ILogRedactor _logRedactor;
        private readonly ISharedInstanceManager _packs;
        private readonly IApiClient _api;

        private const string LogHost = "https://api.mclo.gs/1/log";

        public LaunchHandler(
            ISettingsManager settings,
            IGameLauncher games,
            LaunchPromptBridge prompt,
            IJobManager jobs,
            ICrashActions crashActions,
            IProcessRunner processes,
            ILocalServerManager localServers,
            IServerPing serverPing,
            ILogRedactor logRedactor,
            ISharedInstanceManager packs,
            IApiClient api,
            IAppLog appLog,
            ITextHelper textHelper)
            : base(appLog, textHelper)
        {
            _settings = settings;
            _games = games;
            _prompt = prompt;
            _jobs = jobs;
            _crashActions = crashActions;
            _processes = processes;
            _localServers = localServers;
            _serverPing = serverPing;
            _logRedactor = logRedactor;
            _packs = packs;
            _api = api;
        }

        public override void Register(MessageRouter router, MainWindow window)
        {
            router.On<LaunchData>("instances.launch", async (request, _) =>
            {
                TextHelper.RequireId(request.Id);
                var quickPlay = request.World != null || request.Server != null ? new QuickPlay(request.World, request.Server) : null;
                if (request.Server != null && !await _serverPing.IsValidAddress(request.Server))
                {
                    throw new AxoException("servers.addressInvalid");
                }

                await _settings.UpdateState(state => { state.LastInstance = request.Id; return Task.CompletedTask; });
                return await StartJob(launch(request.Id, quickPlay));
            });

            async Task launch(string instanceId, QuickPlay? quickPlay)
            {
                await _packs.EnsureCurrent(instanceId, CancellationToken.None);
                await _games.Launch(instanceId, quickPlay);
            }

            router.On<IdData>("instances.stop", async (request, _) =>
            {
                await _games.Stop(request.Id);
                return null;
            });

            router.On("games.running", () => Task.FromResult<object?>(_games.Running));

            router.On<PromptIdData>("launch.promptShown", async (request, _) => await _prompt.Shown(request.PromptId));
            router.On<ResolveData>("launch.resolve", async (request, _) => await _prompt.Resolve(request.PromptId,
                new PromptDecision(request.Choice, request.Actions, request.Silence)));

            router.On<CrashActionData>("crash.action", async (request, _) =>
            {
                await _jobs.Run("crash.action", new TextRef("crash.fixing"), job => _crashActions.Run(request.Id, request.Action, request.File, job), request.Id);
                return null;
            });

            router.On("console.sources", () => Task.FromResult<object?>(_processes.All.Select(process => new
            {
                key = process.Key,
                kind = process.Key.StartsWith("server:") ? "server" : "instance",
                id = process.Key[(process.Key.IndexOf(':') + 1)..],
                running = !process.HasExited,
                startedAt = process.StartedAt
            }).ToList()));

            router.On<ConsoleData>("console.lines", async (request, _) =>
                await _processes.GetIncludingExited(request.Key) is { } process ? await process.Lines(Math.Clamp(request.Max, 1, 20_000)) : []);

            router.On<ConsoleData>("console.copy", async (request, _) =>
            {
                var process = await _processes.GetIncludingExited(request.Key);
                var lines = process == null ? [] : await process.Lines(Math.Clamp(request.Max, 1, 20_000));
                return await _logRedactor.RedactForSharing(string.Join('\n', lines.Select(logLine => logLine.Text)));
            });

            router.On<ConsoleData>("console.share", async (request, _) =>
            {
                var process = await _processes.GetIncludingExited(request.Key);
                var lines = process == null ? [] : await process.Lines(Math.Clamp(request.Max, 1, 20_000));
                if (lines.Count == 0)
                {
                    throw new AxoException("console.shareEmpty");
                }
                var text = await _logRedactor.RedactForSharing(string.Join('\n', lines.Select(logLine => logLine.Text)));
                return await uploadLog(text);
            });

            router.On<CommandData>("console.command", async (request, _) =>
            {
                await _localServers.SendCommand(request.Id, request.Command);
                return null;
            });
        }

        private async Task<string> uploadLog(string text)
        {
            try
            {
                using var response = await _api.Send(() => Task.FromResult(new HttpRequestMessage(HttpMethod.Post, LogHost)
                {
                    Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("content", text)])
                }), CancellationToken.None);
                await _api.EnsureSuccess(response, CancellationToken.None);
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if (json.RootElement.TryGetProperty("url", out var url) && url.GetString() is { Length: > 0 } link)
                {
                    return link;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
            {
                AppLog.Warn($"Log-Upload fehlgeschlagen: {exception.Message}");
            }
            throw new AxoException("console.shareFailed");
        }
    }
}
