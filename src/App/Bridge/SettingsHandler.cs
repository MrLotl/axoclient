using AxoClient.App.Bridge.Requests;
using AxoClient.Common;
using AxoClient.DataModel.Settings;
using AxoClient.Diagnostics.Contract;
using AxoClient.Game.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Settings.Contract;
using AxoClient.Updates.Contract;
using Microsoft.Win32;

namespace AxoClient.App.Bridge
{
    public class SettingsHandler : BridgeHandler
    {
        private readonly ISettingsManager _settings;
        private readonly IJavaManager _java;
        private readonly IUpdateManager _launcherUpdates;
        private readonly IJobManager _jobs;
        private readonly IDiagnosticsManager _diagnostics;
        private readonly IStorageManager _storage;
        private readonly IProcessRunner _processes;
        private readonly FileRefs _files;
        private readonly IAppearance _appearance;
        private readonly ISettingsSync _sync;

        public SettingsHandler(
            ISettingsManager settings,
            IJavaManager java,
            IUpdateManager launcherUpdates,
            IJobManager jobs,
            IDiagnosticsManager diagnostics,
            IStorageManager storage,
            IProcessRunner processes,
            FileRefs files,
            IAppearance appearance,
            ISettingsSync sync,
            IAppLog appLog,
            ITextHelper textHelper)
            : base(appLog, textHelper)
        {
            _settings = settings;
            _sync = sync;
            _java = java;
            _launcherUpdates = launcherUpdates;
            _jobs = jobs;
            _diagnostics = diagnostics;
            _storage = storage;
            _processes = processes;
            _files = files;
            _appearance = appearance;
        }

        public override void Register(MessageRouter router, MainWindow window)
        {
            router.On("settings.get", () => Task.FromResult<object?>(_settings.Current));

            router.On("settings.completeSetup", async _ =>
            {
                if (!_settings.Current.SetupDone)
                {
                    await _settings.Update(settings => { settings.SetupDone = true; return Task.CompletedTask; });
                }

                return _settings.Current;
            });

            router.On<SettingsData>("settings.save", async (request, _) =>
            {
                await _settings.Save(request.Settings);
                await applyAutostart(request.Settings.Autostart);
                return _settings.Current;
            });

            router.On<StateData>("state.update", async (request, _) =>
            {
                Task<string?> View(string? viewMode) => Task.FromResult(viewMode is "grid" or "list" ? viewMode : null);
                Task<string?> Sort(string? sortMode) => Task.FromResult(sortMode is "popular" or "relevance" or "newest" or "updated" ? sortMode : null);
                Task<double?> Size(double? requestedSize) => Task.FromResult<double?>(requestedSize is { } finiteSize && double.IsFinite(finiteSize) ? Math.Clamp(finiteSize, 0, 1) : null);
                Task<string?> InstanceSort(string? sortMode) => Task.FromResult(sortMode is "recent" or "name" or "playtime" or "mods" or "custom" ? sortMode : null);
                await _settings.UpdateState(async state =>
                {
                    state.Views.Instances = await View(request.Instances) ?? state.Views.Instances;
                    state.Views.LocalServers = await View(request.LocalServers) ?? state.Views.LocalServers;
                    state.Views.Modpacks = await View(request.Modpacks) ?? state.Views.Modpacks;
                    state.Views.Content = await View(request.Content) ?? state.Views.Content;
                    state.Views.ContentGridSize = await Size(request.ContentGridSize) ?? state.Views.ContentGridSize;
                    state.Views.ContentListSize = await Size(request.ContentListSize) ?? state.Views.ContentListSize;
                    state.Sort.Modpacks = await Sort(request.SortModpacks) ?? state.Sort.Modpacks;
                    state.Sort.AddMods = await Sort(request.SortAddMods) ?? state.Sort.AddMods;
                    state.Views.InstancesSize = await Size(request.InstancesSize) ?? state.Views.InstancesSize;
                    state.Sort.Instances = await InstanceSort(request.SortInstances) ?? state.Sort.Instances;
                    if (request.InstancesRecent is "true" or "false")
                    {
                        state.Views.InstancesRecent = request.InstancesRecent == "true";
                    }
                    if (request.Order is { Length: <= 500 } order)
                    {
                        state.InstanceOrder = order.Where(id => id is { Length: > 0 and <= 64 }).Distinct().ToList();
                    }
                });
                return _settings.State;
            });

            router.On("sync.state", () => Task.FromResult<object?>(new { hasProfile = _sync.HasProfile }));
            router.On<IdData>("sync.seed", async (request, cancellationToken) =>
            {
                await _sync.Seed(TextHelper.RequireId(request.Id), _settings.Current.Sync, cancellationToken);
                return new { hasProfile = _sync.HasProfile };
            });

            router.On<FoldersData>("folders.save", async (request, _) =>
            {
                var seen = new HashSet<string>();
                var folders = await request.Folders.Take(50).ToAsyncEnumerable()
                    .Where(async (InstanceFolder folder, CancellationToken _) => folder.Id is { Length: > 0 and <= 64 } && (await TextHelper.Clean(folder.Name, 40)).Length > 0)
                    .DistinctBy(folder => folder.Id)
                    .Select(async (InstanceFolder folder, CancellationToken _) => new InstanceFolder
                    {
                        Id = folder.Id,
                        Name = await TextHelper.Clean(folder.Name, 40),
                        Collapsed = folder.Collapsed,
                        Instances = folder.Instances.Where(id => id is { Length: > 0 and <= 64 } && seen.Add(id)).Take(500).ToList()
                    })
                    .ToListAsync();
                await _settings.UpdateState(state => { state.Folders = folders; return Task.CompletedTask; });
                return _settings.State;
            });

            router.On<AccentData>("appearance.contrast", async (request, _) =>
            {
                if (!await _appearance.IsColor(request.From) || !await _appearance.IsColor(request.To))
                {
                    throw new AxoException("errors.invalidInput");
                }

                var accent = new AccentGradient(request.From, request.To, request.Angle);
                return new
                {
                    ratio = Math.Round(await _appearance.MinContrastWithWhite(accent), 2),
                    ok = await _appearance.HasEnoughContrast(accent)
                };
            });

            router.On<JavaRefData>("settings.checkJava", async (request, cancellationToken) =>
            {
                var path = await _files.Resolve(request.FileRef);
                var major = await _java.ReadMajor(path, cancellationToken);
                return new { path, major };
            });

            router.On("java.list", async cancellationToken => await _java.FindAll(cancellationToken));

            router.On("update.state", () => Task.FromResult<object?>(new { available = _launcherUpdates.Available, installed = _launcherUpdates.IsInstalled, previous = _launcherUpdates.PreviousVersion }));
            router.On("update.rollBack", async _ =>
            {
                await _launcherUpdates.RollBack();
                return null;
            });
            router.On("update.check", async cancellationToken => await _launcherUpdates.Check(cancellationToken));
            router.On("update.apply", async () => await StartJob(_jobs.Run("launcher.update", new TextRef("updates.installing"),
                job => _launcherUpdates.ApplyAndRestart(job))));

            router.On("diagnostics.run", async _ => await _jobs.Run("diagnostics", new TextRef("diagnostics.title"), job => _diagnostics.Run(job)));

            router.On("storage.scan", async cancellationToken => await _storage.Scan(cancellationToken));
            router.On<CleanData>("storage.clean", async (request, cancellationToken) =>
            {
                var freed = request.Area switch
                {
                    "backups" => await _storage.CleanBackups(),
                    "game" => await _storage.CleanVersions(cancellationToken),
                    "java" => _processes.AnyRunning() ? throw new AxoException("storage.busy") : await _storage.CleanJava(),
                    "cache" => await _storage.CleanCache(),
                    "logs" => await _storage.CleanLogs(),
                    "gameLogs" => await _storage.CleanGameLogs(),
                    _ => throw new AxoException("errors.invalidInput")
                };
                return new { freed, overview = await _storage.Scan(cancellationToken) };
            });
        }

        private Task applyAutostart(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
                if (key == null)
                {
                    return Task.CompletedTask;
                }

                if (enabled && Environment.ProcessPath is { } exePath)
                {
                    key.SetValue("AxoClient", $"\"{exePath}\" --minimized");
                }
                else
                {
                    key.DeleteValue("AxoClient", throwOnMissingValue: false);
                }
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                AppLog.Warn("Autostart setzen", exception);
            }

            return Task.CompletedTask;
        }
    }
}
