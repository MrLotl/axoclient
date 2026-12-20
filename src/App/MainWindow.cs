using System.Text.Json;
using AxoClient.App.Bridge;
using AxoClient.App.Overlay;
using AxoClient.App.Shell;
using AxoClient.App.Tray;
using AxoClient.Common;
using AxoClient.Instances.Contract;
using AxoClient.DataModel.Settings;
using AxoClient.DataModel.Social;
using AxoClient.Integrations.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Servers.Contract;
using AxoClient.Settings.Contract;
using AxoClient.Social.Contract;
using Photino.NET;

namespace AxoClient.App
{
    public sealed class MainWindow
    {
        private readonly AppHost _host;
        private readonly SingleInstance _single;
        private readonly IAppLog _appLog;
        private readonly IJsonHelper _jsonHelper;
        private readonly ISettingsManager _settings;
        private readonly IGameLauncher _games;
        private readonly ILocalServerManager _localServers;
        private readonly UiServer _server;
        private readonly WindowChrome _windowChrome;
        private readonly TrayIcon _trayIcon;
        private readonly TrayMenuBuilder _trayMenu;
        private readonly JumpList _jumpList;
        private readonly TaskbarProgress _taskbarProgress;
        private readonly PhotinoWindow _window;
        private readonly MessageRouter _router;
        private readonly EventForwarder _forwarder;
        private readonly BrowserSessions _browserSessions;
        private readonly Queue<string> _pending = new();
        private bool _pageReady;
        private bool _hiddenForGame;
        private bool _startHidden;
        private bool _exitRequested;

        public MainWindow(AppHost host, SingleInstance single, IAppLog appLog, IJsonHelper jsonHelper, IExceptionHelper exceptionHelper,
            AppPaths paths, IEventHub events, ISettingsManager settings, IGameLauncher games, INotificationManager notifications,
            IDiscordIntegration discord, ILocalServerManager localServers, UiServer server, WindowChrome windowChrome, GameWindow gameWindow,
            ToastTexts toastTexts, TrayIcon trayIcon, TrayMenuBuilder trayMenu, JumpList jumpList, TaskbarProgress taskbarProgress,
            PrivateOverlay privateOverlay, BrowserSessions browserSessions, IEnumerable<BridgeHandler> handlers)
        {
            _trayMenu = trayMenu;
            _jumpList = jumpList;
            _taskbarProgress = taskbarProgress;
            _host = host;
            _single = single;
            _appLog = appLog;
            _jsonHelper = jsonHelper;
            _settings = settings;
            _games = games;
            _localServers = localServers;
            _server = server;
            _windowChrome = windowChrome;
            _trayIcon = trayIcon;
            var (x, y, width, height) = windowChrome.StartBounds(1280, 800);
            _window = new PhotinoWindow()
                .SetTitle("AxoClient")
                .SetChromeless(true)
                .SetResizable(true)
                .SetUseOsDefaultSize(false)
                .SetUseOsDefaultLocation(false)
                .SetSize(width, height)
                .SetLocation(new System.Drawing.Point(x, y))
                .SetMinSize(1060, 680)
                .SetContextMenuEnabled(false)
                .SetDevToolsEnabled(Environment.GetEnvironmentVariable("AXOCLIENT_DEVTOOLS") == "1")
                .SetJavascriptClipboardAccessEnabled(true)
                .SetGrantBrowserPermissions(false)
                .SetMediaStreamEnabled(false)
                .SetFileSystemAccessEnabled(false)
                .SetNotificationsEnabled(false)
                .SetTemporaryFilesPath(Path.Combine(paths.Cache, "webview"))
                .RegisterWebMessageReceivedHandler((value, message) => _ = onWebMessage(message))
                .RegisterWindowCreatedHandler((_, _) => _ = onWindowCreated())
                .RegisterMaximizedHandler((_, _) => _router!.Emit("window.state", new { maximized = true }))
                .RegisterRestoredHandler((_, _) => _router!.Emit("window.state", new { maximized = false }))
                .RegisterWindowClosingHandler((_, _) => onClosing());

            if (windowIcon(paths.Cache) is { } icon)
            {
                _window.SetIconFile(icon);
            }

            if (privateOverlay.Supported)
            {
                privateOverlay.Start();
            }

            _router = new MessageRouter(send, jsonHelper, appLog, exceptionHelper);
            _browserSessions = browserSessions;
            _ = browserSessions.Attach(_router);
            _forwarder = new EventForwarder(events, _router);
            foreach (var handler in handlers)
            {
                handler.Register(_router, this);
            }

            single.Activated += arguments => {
                _ = handle1();

                async Task handle1()
                {
                    if (!await launchFrom(arguments))
                    {
                        await Invoke(BringToFront);
                    }
                }
            };
            events.Published += (type, value) => {
                _ = handle1();

                async Task handle1()
                {
                    if (type == "app.focus")
                    {
                        await Invoke(BringToFront);
                    }
                    if (type == "launch.prompt" && windowChrome.IsHiddenOrMinimized(_window.WindowHandle))
                    {
                        await Invoke(BringToFront);
                    }
                }
            };
            games.GameStarted += game => {
                _ = handle1();

                async Task handle1()
                {
                    if (settings.Current.Game.WindowMode == WindowMode.Maximized)
                    {
                        await gameWindow.MaximizeWhenShown(game.Pid);
                    }
                    await Invoke(onGameStarted);
                }
            };
            games.GameExited += value => _ = Invoke(afterGameExit);
            notifications.IsInBackground = () => windowChrome.IsInBackground(_window.WindowHandle);
            notifications.IsPlaying = () => games.AnyRunning;
            notifications.ShowToast = item => { _ = handle1(); async Task handle1() { await trayIcon.ShowToast(await toastTexts.Title(item), await toastTexts.Text(item), item); } };
            trayIcon.OpenRequested += () => _ = Invoke(BringToFront);
            trayIcon.ExitRequested += () => _ = Invoke(Exit);
            trayIcon.NavigateRequested += (target, id) => _ = Invoke(async () =>
            {
                await BringToFront();
                _router.Emit("app.navigate", new { target, id });
            });
            trayIcon.JoinRequested += address => _router.Emit("discord.join", new { address });
            trayIcon.ToastClicked += item => _ = Invoke(async () =>
            {
                await BringToFront();
                _router.Emit("notification.open", item);
            });
            discord.JoinRequested += (address, _) => _router.Emit("discord.join", new { address });
        }

        public IntPtr Handle => _window.WindowHandle;

        private async Task<bool> launchFrom(string[] arguments)
        {
            var index = Array.IndexOf(arguments, "--launch");
            if (index < 0 || index + 1 >= arguments.Length || arguments[index + 1] is not { Length: > 0 and <= 64 } instanceId)
            {
                return false;
            }

            await _trayMenu.Launch(instanceId);
            return true;
        }

        public async Task Run(string[] arguments)
        {
            var startHidden = arguments.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
            _startHidden = startHidden;
            if (startHidden)
            {
                _window.SetMinimized(true);
            }

            await _trayIcon.Start();
            _ = _host.Start().ContinueWith(task => {
                _ = handle1();

                async Task handle1()
                {
                    if (task.Exception != null)
                    {
                        _appLog.Error("Dienste konnten nicht starten", task.Exception);
                    }

                    _router.Emit("app.ready", null);
                    await launchFrom(arguments);
                    await _jumpList.Start();
                }
            }, TaskScheduler.Default);
            await _taskbarProgress.Start(Invoke, () => _window.WindowHandle);
            await _server.Start();
            await _browserSessions.Publish(_server.BaseUri);
            _window.Load(_server.BaseUri);
            if (SynchronizationContext.Current is StaSynchronizationContext startup)
            {
                _ = startup.Detach();
            }

            _window.WaitForClose();
            await _browserSessions.Withdraw();
            _taskbarProgress.Dispose();
            _jumpList.Dispose();
            _trayIcon.Dispose();
            _forwarder.Dispose();
            _server.Dispose();
        }

        private async Task onWindowCreated()
        {
            await _windowChrome.KeepTaskbarVisible(_window.WindowHandle);
            if (_startHidden)
            {
                _windowChrome.Hide(_window.WindowHandle);
            }
        }

        private async Task send(string message)
        {
            lock (_pending)
            {
                if (!_pageReady)
                {
                    if (_pending.Count < 1000)
                    {
                        _pending.Enqueue(message);
                    }
                    return;
                }
            }
            await post(message);
        }

        private async Task onWebMessage(string message)
        {
            string[] queued = [];
            lock (_pending)
            {
                if (!_pageReady)
                {
                    _pageReady = true;
                    queued = _pending.ToArray();
                    _pending.Clear();
                }
            }
            foreach (var queuedMessage in queued)
            {
                await post(queuedMessage);
            }
            await _router.Handle(message);
        }

        private async Task post(string message)
        {
            try
            {
                await _window.SendWebMessageAsync(message);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException or ApplicationException)
            {
            }
        }

        public async Task Invoke(Func<Task> action)
        {
            Task? pending = null;
            try
            {
                _window.Invoke(() => pending = action());
            }
            catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException or ApplicationException)
            {
            }

            if (pending != null)
            {
                await pending;
            }
        }

        public async Task Minimize() => await Invoke(() => { _window.SetMinimized(true); return Task.CompletedTask; });

        public async Task ToggleMaximize() => await Invoke(() => { _window.SetMaximized(!_window.Maximized); return Task.CompletedTask; });

        public async Task Close() => await Invoke(async () =>
        {
            if (_settings.Current.RunInBackground)
            {
                _windowChrome.Hide(_window.WindowHandle);
            }
            else
            {
                await exitNow();
            }
        });

        public async Task Exit() => await Invoke(exitNow);

        private Task exitNow()
        {
            _exitRequested = true;
            _window.Close();
            return Task.CompletedTask;
        }

        public async Task Drag() => await Invoke(async () => await _windowChrome.Drag(_window.WindowHandle));

        public async Task Resize(string edge) => await Invoke(async () => await _windowChrome.Resize(_window.WindowHandle, edge));

        public async Task BringToFront()
        {
            _hiddenForGame = false;
            await _windowChrome.BringToFront(_window.WindowHandle);
        }

        public bool IsMaximized => _window.Maximized;

        public async Task<string[]> OpenFile(string title, (string Name, string[] Extensions)[] filters, bool multi)
        {
            var completionSource = new TaskCompletionSource<string[]>();
            await Invoke(async () =>
            {
                try
                {
                    completionSource.TrySetResult(await _window.ShowOpenFileAsync(title, null, multi, filters) ?? []);
                }
                catch (Exception exception)
                {
                    completionSource.TrySetException(exception);
                }

                return;
            });
            return await completionSource.Task;
        }

        public async Task<string?> OpenFolder(string title)
        {
            var completionSource = new TaskCompletionSource<string?>();
            await Invoke(async () =>
            {
                try
                {
                    completionSource.TrySetResult((await _window.ShowOpenFolderAsync(title, null, false))?.FirstOrDefault());
                }
                catch (Exception exception)
                {
                    completionSource.TrySetException(exception);
                }

                return;
            });
            return await completionSource.Task;
        }

        public Task<string?> SaveFile(string title, string suggestedName, (string Name, string[] Extensions)[] filters)
        {
            var completionSource = new TaskCompletionSource<string?>();
            var owner = _window.WindowHandle;
            var thread = new Thread(() =>
            {
                try
                {
                    using var dialog = new System.Windows.Forms.SaveFileDialog
                    {
                        Title = title,
                        FileName = suggestedName,
                        InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                        Filter = string.Join("|", filters.Select(filter => $"{filter.Name}|{string.Join(";", filter.Extensions)}")),
                        AddExtension = true,
                        OverwritePrompt = true
                    };
                    completionSource.TrySetResult(dialog.ShowDialog(new Win32Owner(owner)) == System.Windows.Forms.DialogResult.OK ? dialog.FileName : null);
                }
                catch (Exception exception)
                {
                    completionSource.TrySetException(exception);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            return completionSource.Task;
        }

        private Task onGameStarted()
        {
            switch (_settings.Current.AfterLaunch)
            {
                case AfterLaunch.Minimize:
                    _window.SetMinimized(true);
                    break;
                case AfterLaunch.Hide:
                    _hiddenForGame = true;
                    _windowChrome.Hide(_window.WindowHandle);
                    break;
                case AfterLaunch.Close:
                    if (!_localServers.AnyRunning)
                    {
                        _hiddenForGame = true;
                        _windowChrome.Hide(_window.WindowHandle);
                    }
                    break;
            }

            return Task.CompletedTask;
        }

        private async Task afterGameExit()
        {
            if (_games.AnyRunning)
            {
                return;
            }

            if (_settings.Current.AfterLaunch == AfterLaunch.Close && _hiddenForGame)
            {
                _hiddenForGame = false;
                if (!_settings.Current.RunInBackground)
                {
                    await exitNow();
                }
                return;
            }
            if (_hiddenForGame || _settings.Current.AfterLaunch == AfterLaunch.Minimize)
            {
                await BringToFront();
            }
        }

        private bool onClosing()
        {
            if (!_exitRequested && _settings.Current.RunInBackground)
            {
                _windowChrome.Hide(_window.WindowHandle);
                return true;
            }

            _router.Emit("app.closing", null);
            return false;
        }

        public Task<string> Serialize(object? value) => Task.FromResult(JsonSerializer.Serialize(value, _jsonHelper.Compact));

        private string? windowIcon(string cacheDirectory)
        {
            try
            {
                using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("axoclient.ico");
                if (stream == null)
                {
                    return null;
                }

                var path = Path.Combine(cacheDirectory, "axoclient.ico");
                if (!File.Exists(path) || new FileInfo(path).Length != stream.Length)
                {
                    Directory.CreateDirectory(cacheDirectory);
                    using var file = File.Create(path);
                    stream.CopyTo(file);
                }
                return path;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _appLog.Warn("Fenstersymbol", exception);
                return null;
            }
        }
    }

    public class ToastTexts
    {
        public Task<string> Title(NotificationItem item) =>
            Task.FromResult(item.Type != "chatMessage" || item.Text.Params?.GetValueOrDefault("name")?.ToString() is not { Length: > 0 } name ? "AxoClient"
            : item.Text.Code == "notifications.partyMessage" ? $"{name} (Gruppe)" : name);

        public async Task<string> Text(NotificationItem item)
        {
            Task<string> parameter(string key) => Task.FromResult(InviteAddress.Label(item.Text.Params?.GetValueOrDefault(key)?.ToString() ?? ""));
            return item.Type switch
            {
                "friendRequest" => $"{await parameter("name")} möchte mit dir befreundet sein.",
                "friendAccepted" => $"{await parameter("name")} hat deine Anfrage angenommen.",
                "friendOnline" => $"{await parameter("name")} ist online.",
                "friendOnServer" => $"{await parameter("name")} spielt auf {await parameter("server")}.",
                "friendOpenWorld" => $"{await parameter("name")} hat eine Welt zum Nachjoinen geöffnet.",
                "invite" => $"{await parameter("name")} lädt dich ein.",
                "chatMessage" => await parameter("text"),
                "partyInvite" => $"{await parameter("name")} lädt dich in eine Gruppe ein.",
                "partyMove" => $"{await parameter("name")} holt die Gruppe auf {await parameter("address")}.",
                "packInvite" => $"{await parameter("name")} teilt die Instanz „{await parameter("title")}“ mit dir.",
                "packUpdate" => $"{await parameter("name")} hat „{await parameter("title")}“ aktualisiert.",
                "inbox" => $"{await parameter("name")} hat dir etwas geschickt.",
                "modUpdates" => $"Updates für {await parameter("instance")} verfügbar.",
                "modpackUpdates" => $"Modpack-Update für {await parameter("instance")} verfügbar.",
                "launcherUpdate" => $"AxoClient {await parameter("version")} ist verfügbar.",
                "jobFinished" => "Download abgeschlossen.",
                "authExpired" => "Bitte melde dich erneut an.",
                "lowDiskSpace" => "Der Speicherplatz wird knapp.",
                "serverCrashed" => $"Der Server {await parameter("server")} wurde unerwartet beendet.",
                "serverPlayerJoined" => $"{await parameter("player")} ist auf {await parameter("server")}.",
                "capeReview" => "Dein Cape wurde geprüft.",
                "performanceDrop" => $"{await parameter("name")} läuft seit der letzten Mod-Änderung etwa {await parameter("percent")} % langsamer.",
                _ => "Neue Benachrichtigung"
            };
        }
    }

    internal sealed class Win32Owner : System.Windows.Forms.IWin32Window
    {
        public Win32Owner(IntPtr handle)
        {
            Handle = handle;
        }

        public IntPtr Handle { get; }
    }
}
