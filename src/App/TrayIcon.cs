using System.Drawing;
using System.Drawing.Drawing2D;
using AxoClient.App.Tray;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.App
{
    /// <summary>
    /// Symbol im Infobereich der Taskleiste: hält den Launcher im Hintergrund erreichbar (eigenes Menü) und zeigt
    /// Benachrichtigungen im Stil von AxoClient. Bei Ungelesenem bekommt das Symbol einen Punkt. Läuft auf einem eigenen
    /// STA-Thread mit WinForms-Nachrichtenschleife, unabhängig vom Photino-Fenster. Alle Ereignisse kommen auf diesem
    /// Thread an; der Empfänger muss selbst ins Fenster wechseln.
    /// </summary>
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

        /// <summary>Linksklick auf das Symbol oder "Öffnen" im Menü.</summary>
        public event Action? OpenRequested;

        /// <summary>"Beenden" im Menü.</summary>
        public event Action? ExitRequested;

        /// <summary>Zu einer Stelle in der Oberfläche springen (Ziel, Kennung).</summary>
        public event Action<string, string?>? NavigateRequested;

        /// <summary>Einem Freund nachjoinen.</summary>
        public event Action<string>? JoinRequested;

        /// <summary>Klick auf eine Benachrichtigung.</summary>
        public event Action<NotificationItem>? ToastClicked;

        public void Start()
        {
            if (_dispatcher != null)
            {
                return;
            }

            var thread = new Thread(runMessageLoop) { IsBackground = true, Name = "AxoClient Infobereich" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            _ready.Wait(TimeSpan.FromSeconds(5));
            _events.Published += onEvent;
        }

        public void ShowToast(string title, string text, NotificationItem item) => _ = showToast(title, text, item);

        private async Task showToast(string title, string text, NotificationItem item)
        {
            var sender = _toastBuilder.Sender(item);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var head = sender == null ? null : await _heads.Load(sender, timeout.Token);
            runOnTrayThread(() =>
            {
                if (_fonts == null)
                {
                    return;
                }

                var actions = _toastBuilder.Actions(item, address => JoinRequested?.Invoke(address), (target, id) => NavigateRequested?.Invoke(target, id));
                _toasts.Show(new ToastWindow(_fonts, _theme, _icons, title, text, head, _toastBuilder.Icon(item), actions, () => ToastClicked?.Invoke(item)));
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
                // Synchron, damit das Symbol sicher verschwindet, bevor der Prozess endet (sonst bleibt ein Geist-Symbol)
                dispatcher.Invoke(System.Windows.Forms.Application.ExitThread);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
            {
                // Schleife ist schon beendet
            }
        }

        private void onEvent(string type, object? data)
        {
            if (type is "notifications.changed" or "notification.new" or "chat.unread")
            {
                runOnTrayThread(updateIcon);
            }
        }

        private void updateIcon()
        {
            var unread = _chat.Unread;
            var messages = unread.Friends.Values.Sum() + unread.Party;
            var showUnread = messages > 0 || _notifications.UnreadCount > 0;
            if (_notifyIcon == null || showUnread == _showsUnread)
            {
                return;
            }

            _showsUnread = showUnread;
            _notifyIcon.Icon = showUnread ? _unreadIcon : _plainIcon;
            _notifyIcon.Text = showUnread ? "AxoClient – Neues für dich" : "AxoClient";
        }

        private void runOnTrayThread(Action action)
        {
            var dispatcher = _dispatcher;
            if (dispatcher == null || dispatcher.IsDisposed)
            {
                return;
            }

            try
            {
                dispatcher.BeginInvoke(action);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
            {
            }
        }

        private void runMessageLoop()
        {
            try
            {
                _dispatcher = new System.Windows.Forms.Control();
                _ = _dispatcher.Handle; // Fenster-Handle jetzt anlegen, damit BeginInvoke auf diesem Thread landet
                _fonts = new TrayFonts();
                _menuWindow = new TrayMenuWindow(_fonts, _theme, _icons);
                _plainIcon = loadIcon();
                _unreadIcon = withDot(_plainIcon);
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

        private async Task openMenu(Point cursor)
        {
            try
            {
                var items = await Task.Run(() => _menu.Build(CancellationToken.None));
                runOnTrayThread(() =>
                {
                    _toasts.Clear();
                    _menuWindow?.Open(items, cursor);
                });
                // Köpfe, die erst geladen werden mussten, gleich nachreichen
                await Task.Delay(TimeSpan.FromMilliseconds(700));
                var refreshed = await Task.Run(() => _menu.Build(CancellationToken.None));
                runOnTrayThread(() => _menuWindow?.UpdateItems(refreshed));
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _appLog.Warn("Menü im Infobereich", exception);
            }
        }

        private Icon loadIcon()
        {
            using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("axoclient.ico");
            return stream == null
                ? (Icon)SystemIcons.Application.Clone()
                : new Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
        }

        /// <summary>Dasselbe Symbol mit rotem Punkt oben rechts (Ungelesenes).</summary>
        private Icon withDot(Icon icon)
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
                return (Icon)temporary.Clone();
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
