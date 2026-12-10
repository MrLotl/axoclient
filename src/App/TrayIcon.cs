using System.Drawing;
using System.Drawing.Drawing2D;
using AxoClient.App.Tray;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.App
{
    public sealed class TrayIcon : IDisposable
    {
        private readonly TrayMenuBuilder _menu;
        private readonly ToastBuilder _toastBuilder;
        private readonly PlayerHeads _heads;
        private readonly TrayTheme _theme;
        private readonly TrayIconPainter _icons;
        private readonly INotificationManager _notifications;
        private readonly IChatManager _chat;
        private readonly IEventHub _events;
        private readonly IAppLog _appLog;
        private readonly ManualResetEventSlim _ready = new(false);
        private readonly ToastStack _toasts = new();
        private System.Windows.Forms.Control? _dispatcher;
        private System.Windows.Forms.NotifyIcon? _notifyIcon;
        private TrayMenuWindow? _menuWindow;
        private TrayFonts? _fonts;
        private Icon? _plainIcon;
        private Icon? _unreadIcon;
        private bool _showsUnread;

        public TrayIcon(
            TrayMenuBuilder menu,
            ToastBuilder toastBuilder,
            PlayerHeads heads,
            TrayTheme theme,
            TrayIconPainter icons,
            INotificationManager notifications,
            IChatManager chat,
            IEventHub events,
            IAppLog appLog)
        {
            _menu = menu;
            _toastBuilder = toastBuilder;
            _heads = heads;
            _theme = theme;
            _icons = icons;
            _notifications = notifications;
            _chat = chat;
            _events = events;
            _appLog = appLog;
            menu.Open = () => OpenRequested?.Invoke();
            menu.Exit = () => ExitRequested?.Invoke();
            menu.Navigate = (target, id) => NavigateRequested?.Invoke(target, id);
            menu.Join = address => JoinRequested?.Invoke(address);
        }

        public event Action? OpenRequested;

        public event Action? ExitRequested;

        public event Action<string, string?>? NavigateRequested;

        public event Action<string>? JoinRequested;

        public event Action<NotificationItem>? ToastClicked;

        public Task Start()
        {
            if (_dispatcher != null)
            {
                return Task.CompletedTask;
            }

            var thread = new Thread(runMessageLoop) { IsBackground = true, Name = "AxoClient Infobereich" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            _ready.Wait(TimeSpan.FromSeconds(5));
            _events.Published += onEvent;
            return Task.CompletedTask;
        }

        public Task ShowToast(string title, string text, NotificationItem item)
        {
            _ = showToast(title, text, item);
            return Task.CompletedTask;
        }

        private async Task showToast(string title, string text, NotificationItem item)
        {
            var sender = await _toastBuilder.Sender(item);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var head = sender == null ? null : await _heads.Load(sender, timeout.Token);
            await runOnTrayThread(async () =>
            {
                if (_fonts == null)
                {
                    return;
                }

                var actions = await _toastBuilder.Actions(item, address => JoinRequested?.Invoke(address), (target, id) => NavigateRequested?.Invoke(target, id));
                await _toasts.Show(new ToastWindow(_fonts, _theme, _icons, title, text, head, await _toastBuilder.Icon(item), actions, () => ToastClicked?.Invoke(item)));
            });
        }

        public void Dispose()
        {
            _events.Published -= onEvent;
            var dispatcher = _dispatcher;
            if (dispatcher == null || dispatcher.IsDisposed)
            {
                return;
            }

            try
            {
                dispatcher.Invoke(System.Windows.Forms.Application.ExitThread);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
            {
            }
        }

        private void onEvent(string type, object? data)
        {
            _ = handle1();

            async Task handle1()
            {
                if (type is "notifications.changed" or "notification.new" or "chat.unread")
                {
                    await runOnTrayThread(updateIcon);
                }
            }
        }

        private Task updateIcon()
        {
            var unread = _chat.Unread;
            var messages = unread.Friends.Values.Sum() + unread.Party;
            var showUnread = messages > 0 || _notifications.UnreadCount > 0;
            if (_notifyIcon == null || showUnread == _showsUnread)
            {
                return Task.CompletedTask;
            }

            _showsUnread = showUnread;
            _notifyIcon.Icon = showUnread ? _unreadIcon : _plainIcon;
            _notifyIcon.Text = showUnread ? "AxoClient – Neues für dich" : "AxoClient";
            return Task.CompletedTask;
        }

        private Task runOnTrayThread(Func<Task> action)
        {
            var dispatcher = _dispatcher;
            if (dispatcher == null || dispatcher.IsDisposed)
            {
                return Task.CompletedTask;
            }

            try
            {
                dispatcher.BeginInvoke(action);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
            {
            }

            return Task.CompletedTask;
        }

        private void runMessageLoop()
        {
            _ = handle1();

            async Task handle1()
            {
                try
                {
                    _dispatcher = new System.Windows.Forms.Control();
                    _ = _dispatcher.Handle;
                    _fonts = new TrayFonts();
                    _menuWindow = new TrayMenuWindow(_fonts, _theme, _icons);
                    _plainIcon = await loadIcon();
                    _unreadIcon = await withDot(_plainIcon);
                    _notifyIcon = new System.Windows.Forms.NotifyIcon { Icon = _plainIcon, Text = "AxoClient", Visible = true };
                    _notifyIcon.MouseUp += (_, mouseEvent) =>
                    {
                        if (mouseEvent.Button == System.Windows.Forms.MouseButtons.Left)
                        {
                            OpenRequested?.Invoke();
                        }
                        else if (mouseEvent.Button == System.Windows.Forms.MouseButtons.Right)
                        {
                            _ = openMenu(System.Windows.Forms.Cursor.Position);
                        }
                    };
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    _appLog.Warn("Symbol im Infobereich", exception);
                    _ready.Set();
                    return;
                }

                _ready.Set();
                System.Windows.Forms.Application.Run();

                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _menuWindow.Dispose();
                _unreadIcon.Dispose();
                _plainIcon.Dispose();
                _fonts.Dispose();
                _dispatcher.Dispose();
            }
        }

        private async Task openMenu(Point cursor)
        {
            try
            {
                var items = await Task.Run(() => _menu.Build(CancellationToken.None));
                await runOnTrayThread(async () =>
                {
                    await _toasts.Clear();
                    await (_menuWindow?.Open(items, cursor)??Task.CompletedTask);
                });
                await Task.Delay(TimeSpan.FromMilliseconds(700));
                var refreshed = await Task.Run(() => _menu.Build(CancellationToken.None));
                await runOnTrayThread(async () => await (_menuWindow?.UpdateItems(refreshed)??Task.CompletedTask));
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _appLog.Warn("Menü im Infobereich", exception);
            }
        }

        private Task<Icon> loadIcon()
        {
            using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("axoclient.ico");
            return Task.FromResult(stream == null
                ? (Icon)SystemIcons.Application.Clone()
                : new Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize));
        }

        private Task<Icon> withDot(Icon icon)
        {
            using var bitmap = icon.ToBitmap();
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var size = bitmap.Width * 0.46f;
                using var edge = new SolidBrush(Color.FromArgb(20, 21, 25));
                using var fill = new SolidBrush(_theme.Badge);
                graphics.FillEllipse(edge, bitmap.Width - size, 0, size - 0.5f, size - 0.5f);
                graphics.FillEllipse(fill, bitmap.Width - size + 1, 1, size - 2.5f, size - 2.5f);
            }

            var handle = bitmap.GetHicon();
            try
            {
                using var temporary = Icon.FromHandle(handle);
                return Task.FromResult((Icon)temporary.Clone());
            }
            finally
            {
                DestroyIcon(handle);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);
    }
}
