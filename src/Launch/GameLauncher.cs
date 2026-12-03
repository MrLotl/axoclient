using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Accounts;
using AxoClient.DataModel.Launch;
using AxoClient.DataModel.Settings;
using AxoClient.Game.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;
using CmlLib.Core.Auth;
using CmlLib.Core.ProcessBuilder;

namespace AxoClient.Launch
{
    /// <summary>Startet Instanzen: Pipeline, Prozess bauen, Spielzeit mitschreiben, Abstürze erkennen.</summary>
    public sealed class GameLauncher : IGameLauncher
    {
        private readonly ILaunchPipeline _pipeline;
        private readonly IMinecraftInstaller _installer;
        private readonly IProcessRunner _processes;
        private readonly IJobManager _jobs;
        private readonly IInstanceManager _instances;
        private readonly IActivityTracker _activity;
        private readonly ICrashAnalyzer _crashAnalyzer;
        private readonly AppPaths _paths;
        private readonly IEventHub _events;
        private readonly IPathGuard _pathGuard;
        private readonly IAppLog _appLog;
        private readonly IAppInfo _appInfo;
        private readonly IServerPing _serverPing;
        private readonly IJavaArgumentsHelper _javaArgumentsHelper;
        private readonly IWorkingStates _workingStates;
        private readonly IReadOnlyList<IGameLaunchHook> _hooks;
        private readonly Dictionary<string, LaunchContext> _contexts = new();

        /// <summary>So lange muss eine Sitzung ohne Absturz laufen, damit ihr Stand als funktionierend gilt.</summary>
        private readonly TimeSpan _workingSessionLength = TimeSpan.FromMinutes(2);

        public event Action<RunningGame>? GameStarted;
        public event Action<string>? GameExited;

        public GameLauncher(
            ILaunchPipeline pipeline,
            IMinecraftInstaller installer,
            IProcessRunner processes,
            IJobManager jobs,
            IInstanceManager instances,
            IActivityTracker activity,
            ICrashAnalyzer crashAnalyzer,
            AppPaths paths,
            IEventHub events,
            IEnumerable<IGameLaunchHook> hooks,
            IPathGuard pathGuard,
            IAppLog appLog,
            IAppInfo appInfo,
            IServerPing serverPing,
            IJavaArgumentsHelper javaArgumentsHelper,
            IWorkingStates workingStates)
        {
            _pipeline = pipeline;
            _installer = installer;
            _processes = processes;
            _jobs = jobs;
            _instances = instances;
            _activity = activity;
            _crashAnalyzer = crashAnalyzer;
            _paths = paths;
            _events = events;
            _pathGuard = pathGuard;
            _appLog = appLog;
            _appInfo = appInfo;
            _serverPing = serverPing;
            _javaArgumentsHelper = javaArgumentsHelper;
            _workingStates = workingStates;
            _hooks = hooks.ToList();
        }

        public IReadOnlyList<RunningGame> Running => _processes.All
            .Where(process => !process.HasExited && process.Key.StartsWith("instance:"))
            .Select(process =>
            {
                var id = process.Key["instance:".Length..];
                lock (_contexts)
                {
                    return new RunningGame(id, _contexts.TryGetValue(id, out var value) ? value.Instance.Name : id, process.StartedAt, process.Pid);
                }
            }).ToList();

        public bool AnyRunning => _processes.AnyRunning(processKey => processKey.StartsWith("instance:"));

        public bool IsRunning(string instanceId) => _processes.Get(_instances.ProcessKey(instanceId)) != null;

        /// <summary>Startet eine Instanz als Job. Fortschritt und Dialoge laufen über die Bridge.</summary>
        public Task Launch(string instanceId, QuickPlay? quickPlay = null)
        {
            if (_jobs.IsRunning("launch", instanceId))
            {
                throw new AxoException("launch.alreadyStarting");
            }

            return _jobs.Run("launch", new TextRef("launch.title"), async job =>
            {
                var context = await _pipeline.Prepare(instanceId, quickPlay, job);
                job.Status("launch.starting");
                foreach (var hook in _hooks)
                {
                    try
                    {
                        await hook.BeforeStart(context, job.Token);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        _appLog.Warn($"Vorbereitung vor dem Start ({hook.GetType().Name}) fehlgeschlagen", exception);
                    }
                }

                var process = await buildProcess(context, job.Token);
                lock (_contexts)
                {
                    _contexts[instanceId] = context;
                }

                var running = _processes.Start(_instances.ProcessKey(instanceId), process.StartInfo);
                var key = running.Key;
                running.LineReceived += line => _events.Publish("console.line", new { key, line });
                foreach (var hint in context.Hints)
                {
                    _events.Publish("notify", new { type = "hint", text = hint, instanceId });
                }

                foreach (var hook in _hooks)
                {
                    safeHook(() => hook.OnStarted(context, running));
                }

                GameStarted?.Invoke(new RunningGame(instanceId, context.Instance.Name, running.StartedAt, running.Pid));
                _events.Publish("game.started", new { instanceId });
                _ = watch(context, running);
            }, instanceId);
        }

        public async Task Stop(string instanceId)
        {
            if (_processes.Get(_instances.ProcessKey(instanceId)) is { } running)
            {
                await running.Stop();
            }
        }

        private async Task<System.Diagnostics.Process> buildProcess(LaunchContext context, CancellationToken cancellationToken)
        {
            var session = context.Session ?? throw new AxoException("auth.noAccount");
            var launcher = _installer.CreateLauncher(context.GamePath);
            var option = new MLaunchOption
            {
                Session = new MSession(session.Name, session.AccessToken, session.Uuid.Replace("-", ""))
                {
                    Xuid = session.Xuid,
                    UserType = session.Type == AccountType.Dev ? "legacy" : "msa"
                },
                MaximumRamMb = context.MemoryMb,
                MinimumRamMb = Math.Min(1024, context.MemoryMb),
                GameLauncherName = AppInfo.Name,
                GameLauncherVersion = _appInfo.Version,
                FullScreen = context.Settings.Game.WindowMode == WindowMode.Fullscreen
            };
            if (context.Settings.Game.WindowMode == WindowMode.Window)
            {
                option.ScreenWidth = context.Settings.Game.WindowSize.W;
                option.ScreenHeight = context.Settings.Game.WindowSize.H;
            }
            if (context.JavaOverride is { } java && File.Exists(java))
            {
                option.JavaPath = java;
            }

            if (context.QuickPlay?.Server is { } server && _serverPing.IsValidAddress(server))
            {
                var (host, port) = _serverPing.ParseAddress(server);
                option.ServerIp = host;
                option.ServerPort = port;
            }
            else if (context.QuickPlay?.World is { } world && _pathGuard.IsSafeFileName(world))
            {
                option.QuickPlaySingleplayer = world;
            }

            var jvmArguments = new List<MArgument>();
            if (!string.IsNullOrWhiteSpace(context.Instance.JavaArgs))
            {
                jvmArguments.AddRange(_javaArgumentsHelper.Split(context.Instance.JavaArgs).Select(part => new MArgument(part)));
            }

            foreach (var hook in _hooks)
            {
                jvmArguments.AddRange(hook.JvmArguments(context).Select(jvmArgument => new MArgument(jvmArgument)));
            }

            if (jvmArguments.Count > 0)
            {
                option.ExtraJvmArguments = jvmArguments;
            }

            return await launcher.BuildProcessAsync(context.VersionName!, option, cancellationToken);
        }

        private async Task watch(LaunchContext context, RunningProcess running)
        {
            var exitCode = await running.Exited;
            var end = DateTimeOffset.Now;
            try
            {
                await _activity.AddSession(_paths.PlaytimeJson(context.Instance.Id), ActivitySessionKind.Playtime, running.StartedAt, end);
            }
            catch (Exception exception) when (exception is IOException or AxoException)
            {
                _appLog.Warn("Spielzeit konnte nicht gespeichert werden", exception);
            }

            var (crashText, crashFile, hsErr) = _crashAnalyzer.CollectFiles(context.GameDir, running.StartedAt);
            var crashed = !running.StopRequested && (exitCode != 0 || crashText != null || hsErr != null)
                          // Minecraft beendet sich bei manchen Fehlern mit 0, schreibt aber einen Crash-Report
                          && (end - running.StartedAt).TotalSeconds > 1;
            foreach (var hook in _hooks)
            {
                safeHook(() => hook.OnExited(context, running, exitCode, crashed));
            }

            GameExited?.Invoke(context.Instance.Id);
            _events.Publish("game.exited", new { instanceId = context.Instance.Id, exitCode, crashed });
            _events.Publish("instances.changed");

            if (!crashed)
            {
                // Lief es eine Weile ohne Absturz, ist das der neue funktionierende Stand
                if (end - running.StartedAt >= _workingSessionLength)
                {
                    await saveWorkingState(context.Instance.Id);
                }

                return;
            }

            var content = await _instances.ContentOf(context.Instance.Id).Load();
            var analysis = _crashAnalyzer.Analyze(new CrashInput(exitCode, crashText, hsErr, running.Tail(), crashFile), content);
            analysis = await withWorkingState(context.Instance.Id, analysis);
            _appLog.Info($"Absturz erkannt ({context.Instance.Id}, Exit {exitCode}): {analysis.RuleId ?? "unbekannt"}");
            _events.Publish("game.crashed", new CrashEvent(context.Instance.Id, context.Instance.Name, analysis));
        }

        private async Task saveWorkingState(string instanceId)
        {
            try
            {
                await _workingStates.Save(instanceId);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or AxoException or InvalidDataException)
            {
                _appLog.Warn("Funktionierender Stand konnte nicht gemerkt werden", exception);
            }
        }

        /// <summary>Weichen die Mods vom letzten funktionierenden Stand ab, bietet der Absturz-Dialog die Rückkehr dorthin an.</summary>
        private async Task<CrashAnalysis> withWorkingState(string instanceId, CrashAnalysis analysis)
        {
            try
            {
                if (await _workingStates.Info(instanceId) is { Differs: true } info)
                {
                    return analysis with { Actions = [.. analysis.Actions, "restoreWorking"], WorkingState = info };
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or AxoException)
            {
                _appLog.Warn("Funktionierender Stand nicht lesbar", exception);
            }

            return analysis;
        }

        /// <summary>Letzte Log-Zeilen einer Instanz (laufend oder gerade beendet), für Konsole und Absturz-Dialog.</summary>
        public IReadOnlyList<LogLine> LogOf(string instanceId, int max = 5000) =>
            _processes.GetIncludingExited(_instances.ProcessKey(instanceId))?.Lines(max) ?? [];

        private void safeHook(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                _appLog.Error("Start-Erweiterung fehlgeschlagen", exception);
            }
        }
    }
}
