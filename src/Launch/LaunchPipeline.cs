using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Launch;
using AxoClient.Game.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Settings.Contract;

namespace AxoClient.Launch
{
    public sealed class LaunchPipeline : ILaunchPipeline
    {
        private readonly ILaunchPrompt _prompt;
        private readonly IInstanceManager _instances;
        private readonly IMinecraftInstaller _installer;
        private readonly ISettingsManager _settings;
        private readonly IAppLog _appLog;
        private readonly IExceptionHelper _exceptionHelper;
        private const int MaxRoundsPerPhase = 4;
        private readonly IReadOnlyList<ILaunchCheck> _checks;

        public async Task<LaunchContext> Prepare(string instanceId, QuickPlay? quickPlay, JobContext job)
        {
            var instance = await _instances.Get(instanceId, job.Token);
            var gameDirectory = await _instances.GameDirectory(instanceId);
            var context = new LaunchContext
            {
                LaunchId = Guid.NewGuid().ToString("N")[..12],
                Instance = instance,
                Content = await (await _instances.ContentOf(instanceId)).Load(job.Token),
                Settings = _settings.Current,
                GamePath = await _installer.PathFor(gameDirectory),
                GameDir = gameDirectory,
                QuickPlay = quickPlay
            };
            await runChecks(context, job, startPhase: LaunchPhase.Environment, endPhase: LaunchPhase.Resources, interactive: true);

            if (context.VersionName == null || context.Instance.Loader.Version == null && context.Instance.Loader.Type != LoaderType.Vanilla)
            {
                await runChecks(context, job, LaunchPhase.GameFiles, LaunchPhase.GameFiles, interactive: true);
                if (context.VersionName == null)
                {
                    throw new AxoException("pipeline.gameFiles.failed");
                }
            }

            context.Content = await (await _instances.ContentOf(instanceId)).Update(document => { document.CheckedAt = DateTimeOffset.UtcNow; return Task.CompletedTask; }, job.Token);
            return context;
        }

        private readonly HashSet<string> _notARepair = ["account", "running", "internet", "disk", "gameFiles", "axomod", "joinRelay",
            "unknownFiles"];

        public async Task<bool> IsRepairIssue(CheckResult result, ContentDocument content)
        {
            if (result.Severity == Severity.Ok || _notARepair.Contains(result.CheckId))
            {
                return false;
            }
            if (result.Severity == Severity.AutoFix)
            {
                return result.CheckId == "contentFiles";
            }

            if (result.Key == "ram-not-free")
            {
                return false;
            }

            return !(await CanIgnore(result) && content.IgnoredWarnings.Contains(result.Key!));
        }

        public async Task<bool> CanIgnore(CheckResult result) =>
            result.CanSilence && result.Key != null
            && (result.Severity == Severity.Warning || result.Severity == Severity.Blocker && await phaseOf(result.CheckId) is { } phase && await canStartAnyway(phase));

        public async Task Ignore(string instanceId, string checkId, int index, CancellationToken cancellationToken)
        {
            var (_, issues) = await collectIssues(instanceId, "ignore", cancellationToken);
            if (index < 0 || index >= issues.Count || issues[index].CheckId != checkId || !await CanIgnore(issues[index]))
            {
                throw new AxoException("content.issueGone");
            }

            var key = issues[index].Key!;
            await _appLog.Info($"Meldung ausgeblendet: {checkId} ({key})");
            await (await _instances.ContentOf(instanceId)).Update(document =>
            {
                if (!document.IgnoredWarnings.Contains(key))
                {
                    document.IgnoredWarnings.Add(key);
                }

                return Task.CompletedTask;
            });
        }

        private Task<LaunchPhase?> phaseOf(string checkId) => Task.FromResult(_checks.FirstOrDefault(check => check.Id == checkId)?.Phase);

        public async Task<IReadOnlyList<CheckResult>> Diagnose(string instanceId, CancellationToken cancellationToken) =>
            (await collectIssues(instanceId, "diagnose", cancellationToken)).Issues;

        public async Task RepairOne(string instanceId, string checkId, int index, string? actionId, JobContext job)
        {
            var (context, issues) = await collectIssues(instanceId, "repair", job.Token);
            if (index < 0 || index >= issues.Count || issues[index].CheckId != checkId)
            {
                throw new AxoException("content.issueGone");
            }

            var issue = issues[index];
            var action = issue.Actions.FirstOrDefault(candidateAction => candidateAction.Id == actionId)
                         ?? issue.Actions.FirstOrDefault(candidateAction => candidateAction.Primary) ?? issue.Actions.FirstOrDefault()
                         ?? throw new AxoException("content.issueGone");
            await _appLog.Info($"Reparatur einzeln: {issue.CheckId}/{action.Id} ({issue.Message.Code})");
            await action.Run(context, job.Sub(0, 1));
        }

        private async Task<(LaunchContext Ctx, List<CheckResult> Issues)> collectIssues(string instanceId, string launchId,
            CancellationToken cancellationToken)
        {
            var instance = await _instances.Get(instanceId, cancellationToken);
            var gameDirectory = await _instances.GameDirectory(instanceId);
            var context = new LaunchContext
            {
                LaunchId = launchId,
                Instance = instance,
                Content = await (await _instances.ContentOf(instanceId)).Load(cancellationToken),
                Settings = _settings.Current,
                GamePath = await _installer.PathFor(gameDirectory),
                GameDir = gameDirectory
            };
            var results = new List<CheckResult>();
            foreach (var check in _checks.Where(check => !_notARepair.Contains(check.Id)))
            {
                try
                {
                    results.AddRange(await check.Run(context, cancellationToken));
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _appLog.Warn($"Prüfung {check.Id} für die Diagnose fehlgeschlagen", exception);
                }
            }
            return (context, await results.ToAsyncEnumerable().Where(async (CheckResult result, CancellationToken _) => await IsRepairIssue(result, context.Content)).ToListAsync());
        }

        public async Task<int> RepairAll(string instanceId, JobContext job)
        {
            var instance = await _instances.Get(instanceId, job.Token);
            var gameDirectory = await _instances.GameDirectory(instanceId);
            var context = new LaunchContext
            {
                LaunchId = "repair",
                Instance = instance,
                Content = await (await _instances.ContentOf(instanceId)).Load(job.Token),
                Settings = _settings.Current,
                GamePath = await _installer.PathFor(gameDirectory),
                GameDir = gameDirectory
            };
            var fixedCount = 0;
            foreach (var phase in new[] { LaunchPhase.Content, LaunchPhase.Compatibility, LaunchPhase.Resources })
            {
                var results = await runPhase(context, phase, job.Token);
                foreach (var result in await results.ToAsyncEnumerable().Where(async (CheckResult result, CancellationToken _) => await IsRepairIssue(result, context.Content) && result.Actions.Count > 0).ToListAsync())
                {
                    var action = result.Actions.FirstOrDefault(candidateAction => candidateAction.Primary) ?? result.Actions[0];
                    if (action.Id is "switch" or "retry" or "login")
                    {
                        continue;
                    }

                    try
                    {
                        await action.Run(context, job.Sub(0, 1));
                        fixedCount++;
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        _appLog.Warn($"Reparatur {result.CheckId}/{action.Id} fehlgeschlagen", exception);
                    }
                }
                context.Content = await (await _instances.ContentOf(instanceId)).Load(job.Token);
                context.Instance = await _instances.Get(instanceId, job.Token);
            }
            return fixedCount;
        }

        private async Task runChecks(LaunchContext context, JobContext job, LaunchPhase startPhase, LaunchPhase endPhase, bool interactive)
        {
            var phases = Enum.GetValues<LaunchPhase>().Where(value => value >= startPhase && value <= endPhase).ToList();
            var answered = new HashSet<string>();
            for (var phaseIndex = 0; phaseIndex < phases.Count; phaseIndex++)
            {
                var phase = phases[phaseIndex];
                var progressFrom = (double)phaseIndex / phases.Count;
                var progressTo = (double)(phaseIndex + 1) / phases.Count;
                await job.Report(progressFrom, new TextRef($"pipeline.phase.{char.ToLowerInvariant(phase.ToString()[0])}{phase.ToString()[1..]}"));

                for (var round = 0; ; round++)
                {
                    var results = await runPhase(context, phase, job.Token);

                    var failedFixes = new List<CheckResult>();
                    foreach (var fix in results.Where(result => result.Severity == Severity.AutoFix))
                    {
                        try
                        {
                            await job.Report(progressFrom, fix.Message);
                            await _appLog.Info($"Start {context.LaunchId}: Auto-Fix {fix.CheckId} ({fix.Message.Code})");
                            var sub = new JobContextScope(job, progressFrom, progressTo);
                            await fix.AutoFix!.Run(context, sub.Context);
                        }
                        catch (AxoException exception) when (exception.Code.StartsWith("content.modLock.", StringComparison.Ordinal))
                        {
                            context.Hints.Add(new TextRef("pipeline.modLockSkipped", ("what", fix.Message.Code)));
                        }
                        catch (Exception exception) when (exception is not OperationCanceledException and not LaunchAbortedException)
                        {
                            _appLog.Warn($"Auto-Fix {fix.CheckId} fehlgeschlagen", exception);
                            var severity = phase is LaunchPhase.Content or LaunchPhase.Compatibility ? Severity.Warning : Severity.Blocker;
                            failedFixes.Add(new CheckResult(fix.CheckId, severity,
                                new TextRef("pipeline.autoFixFailed", ("what", fix.Message.Code), ("reason", (await _exceptionHelper.Describe(exception)).Code)),
                                [new CheckAction("retry", new TextRef("pipeline.action.retry"), (_, _) => Task.CompletedTask, true)],
                                CanSilence: false, Detail: await _exceptionHelper.Describe(exception)));
                        }
                    }
                    if (results.Any(result => result.Severity == Severity.AutoFix))
                    {
                        context.Content = await (await _instances.ContentOf(context.Instance.Id)).Load(job.Token);
                    }

                    var ignored = context.Content.IgnoredWarnings.ToHashSet();
                    var issues = (await results.ToAsyncEnumerable()
                        .Where(async (CheckResult result, CancellationToken _) => !(await CanIgnore(result) && ignored.Contains(result.Key!)))
                        .Where(async (CheckResult result, CancellationToken _) => result.Severity == Severity.Blocker
                                    || result.Severity == Severity.Warning && !answered.Contains(await warningKey(result))).ToListAsync())
                        .Concat(failedFixes)
                        .ToList();
                    if (issues.Count == 0)
                    {
                        break;
                    }

                    if (!interactive || round >= MaxRoundsPerPhase)
                    {
                        throw new AxoException("pipeline.blocked");
                    }

                    var views = await issues.ToAsyncEnumerable().Select(async (CheckResult issue, int index, CancellationToken _) => await toView(issue, index, phase)).ToListAsync();
                    var decision = await _prompt.Ask(context.LaunchId, context.Instance.Id, phase, views, job.Token);
                    if (decision.Choice == PromptChoice.Cancel)
                    {
                        throw new OperationCanceledException();
                    }

                    foreach (var warning in issues.Where(issue => issue.Severity == Severity.Warning))
                    {
                        answered.Add(await warningKey(warning));
                    }

                    var mustFix = await issues.ToAsyncEnumerable().AnyAsync(async (CheckResult issue, CancellationToken _) => issue.Severity == Severity.Blocker && !await canStartAnyway(phase));
                    if (decision.Choice == PromptChoice.StartAnyway && !mustFix)
                    {
                        await silence(context, issues, views, decision.Silence);
                        break;
                    }

                    for (var index = 0; index < issues.Count; index++)
                    {
                        var issue = issues[index];
                        var actionId = decision.Actions?.GetValueOrDefault(views[index].Id);
                        if (decision.Choice == PromptChoice.StartAnyway && (issue.Severity == Severity.Warning || await canStartAnyway(phase)))
                        {
                            continue;
                        }

                        var action = issue.Actions.FirstOrDefault(candidateAction => candidateAction.Id == actionId) ?? issue.Actions.FirstOrDefault();
                        if (action == null)
                        {
                            continue;
                        }

                        await job.Report(progressFrom, action.Label);
                        await action.Run(context, new JobContextScope(job, progressFrom, progressTo).Context);
                    }
                    await silence(context, issues, views, decision.Silence);
                    context.Content = await (await _instances.ContentOf(context.Instance.Id)).Load(job.Token);
                    context.Instance = await _instances.Get(context.Instance.Id, job.Token);
                }
            }
            await job.Report(1, new TextRef("pipeline.phase.ready"));
        }

        private Task<string> warningKey(CheckResult result) => Task.FromResult(result.Key ?? $"{result.CheckId}:{result.Message.Code}");

        private readonly TimeSpan _checkTimeout = TimeSpan.FromSeconds(45);

        public LaunchPipeline(
            IEnumerable<ILaunchCheck> checks,
            ILaunchPrompt prompt,
            IInstanceManager instances,
            IMinecraftInstaller installer,
            ISettingsManager settings,
            IAppLog appLog,
            IExceptionHelper exceptionHelper)
        {
            _prompt = prompt;
            _instances = instances;
            _installer = installer;
            _settings = settings;
            _appLog = appLog;
            _exceptionHelper = exceptionHelper;
            _checks = checks.ToList();
        }

        private async Task<List<CheckResult>> runPhase(LaunchContext context, LaunchPhase phase, CancellationToken cancellationToken)
        {
            var results = new List<CheckResult>();
            foreach (var check in _checks.Where(check => check.Phase == phase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var started = System.Diagnostics.Stopwatch.StartNew();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(_checkTimeout);
                try
                {
                    results.AddRange(await Task.Run(() => check.Run(context, timeout.Token), cancellationToken).WaitAsync(_checkTimeout, cancellationToken));
                }
                catch (Exception exception) when (exception is TimeoutException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
                {
                    _appLog.Warn($"Start {context.LaunchId}: Prüfung {check.Id} nach {started.Elapsed.TotalSeconds:0} s abgebrochen");
                    context.Hints.Add(new TextRef("pipeline.checkSkipped", ("check", check.Id)));
                    continue;
                }
                await _appLog.Info($"Start {context.LaunchId}: Prüfung {check.Id} fertig ({started.ElapsedMilliseconds} ms)");
            }
            return results;
        }

        private async Task silence(LaunchContext context, List<CheckResult> issues, List<IssueView> views, IReadOnlyCollection<string>? silence)
        {
            if (silence is not { Count: > 0 })
            {
                return;
            }

            var keys = await issues.ToAsyncEnumerable().Where(async (CheckResult issue, int index, CancellationToken _) => await CanIgnore(issue) && silence.Contains(views[index].Id))
                .Select(issue => issue.Key!).ToListAsync();
            if (keys.Count == 0)
            {
                return;
            }

            await (await _instances.ContentOf(context.Instance.Id)).Update(document =>
            {
                foreach (var key in keys.Where(key => !document.IgnoredWarnings.Contains(key)))
                {
                    document.IgnoredWarnings.Add(key);
                }

                return Task.CompletedTask;
            });
        }

        private async Task<IssueView> toView(CheckResult result, int index, LaunchPhase phase) => new(
            $"{result.CheckId}-{index}", result.Severity, result.Message, result.Detail,
            result.Actions.Select(action => new ActionView(action.Id, action.Label, action.Primary)).ToList(),
            await CanIgnore(result),
            result.Severity != Severity.Blocker || await canStartAnyway(phase));

        private Task<bool> canStartAnyway(LaunchPhase phase) => Task.FromResult(phase is LaunchPhase.Content or LaunchPhase.Compatibility);

        private sealed class JobContextScope
        {
            public JobContextScope(JobContext parent, double from, double to)
            {
                Context = parent.Sub(from, to);
            }

            public JobContext Context { get; }
        }
    }
}
