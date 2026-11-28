using AxoClient.Common;
using AxoClient.DataModel.Social;

namespace AxoClient.App
{
    /// <summary>
    /// Symbol im Infobereich der Taskleiste: hält den Launcher im Hintergrund erreichbar (Öffnen/Beenden) und zeigt
    /// Windows-Benachrichtigungen. Läuft auf einem eigenen STA-Thread mit WinForms-Nachrichtenschleife, unabhängig vom
    /// Photino-Fenster. Alle Ereignisse kommen auf diesem Thread an; der Empfänger muss selbst ins Fenster wechseln.
    /// </summary>
    public sealed class TrayIcon : IDisposable
    {
        private readonly IAppLog _appLog;
        private readonly ManualResetEventSlim _ready = new(false);
        private System.Windows.Forms.Control? _dispatcher;
        private System.Windows.Forms.NotifyIcon? _notifyIcon;
        private NotificationItem? _lastToast;

        public TrayIcon(IAppLog appLog)
        {
            _appLog = appLog;
        }

        /// <summary>Linksklick auf das Symbol oder "Öffnen" im Menü.</summary>
        public event Action? OpenRequested;

        /// <summary>"Beenden" im Menü.</summary>
        public event Action? ExitRequested;

        /// <summary>Klick auf eine Windows-Benachrichtigung.</summary>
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
        }

        public void ShowToast(string title, string text, NotificationItem item)
        {
            runOnTrayThread(() =>
            {
                if (_notifyIcon == null)
                {
                    return;
                }

                _lastToast = item;
                _notifyIcon.ShowBalloonTip(6000, title, text, System.Windows.Forms.ToolTipIcon.None);
            });
        }

        public void Dispose()
        {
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
            System.Windows.Forms.ContextMenuStrip? menu = null;
            try
            {
                _dispatcher = new System.Windows.Forms.Control();
                _ = _dispatcher.Handle; // Fenster-Handle jetzt anlegen, damit BeginInvoke auf diesem Thread landet

                menu = new System.Windows.Forms.ContextMenuStrip();
                var openItem = menu.Items.Add("AxoClient öffnen", null, (_, _) => OpenRequested?.Invoke());
                openItem.Font = new System.Drawing.Font(openItem.Font, System.Drawing.FontStyle.Bold);
                menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                menu.Items.Add("Beenden", null, (_, _) => ExitRequested?.Invoke());

                _notifyIcon = new System.Windows.Forms.NotifyIcon
                {
                    Icon = loadIcon(),
                    Text = "AxoClient",
                    ContextMenuStrip = menu,
                    Visible = true
                };
                _notifyIcon.MouseClick += (_, mouseEvent) =>
                {
                    if (mouseEvent.Button == System.Windows.Forms.MouseButtons.Left)
                    {
                        OpenRequested?.Invoke();
                    }
                };
                _notifyIcon.BalloonTipClicked += (_, _) =>
                {
                    if (_lastToast is { } item)
                    {
                        ToastClicked?.Invoke(item);
                    }
                    else
                    {
                        OpenRequested?.Invoke();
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
            menu.Dispose();
            _dispatcher.Dispose();
        }

        private System.Drawing.Icon loadIcon()
        {
            using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("axoclient.ico");
            if (stream == null)
            {
                return System.Drawing.SystemIcons.Application;
            }

            return new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
        }
    }
}
