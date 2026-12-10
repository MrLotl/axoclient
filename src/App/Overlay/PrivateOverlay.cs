using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using AxoClient.Common;
using AxoClient.Instances.Contract;
using AxoClient.Integrations.Contract;
using AxoClient.Launch.Contract;

namespace AxoClient.App.Overlay
{
    public sealed class PrivateOverlay : IDisposable
    {
        private readonly IAppLog _appLog;
        private readonly IAxoModBridge _bridge;
        private readonly IGameLauncher _games;
        private readonly IInstanceManager _instances;
        private readonly AppPaths _paths;
        private readonly McFontLoader _fontLoader;
        private readonly Dictionary<string, McFont?> _fonts = new();
        private readonly object _lock = new();
        private OverlayWindow? _window;
        private Thread? _thread;

        private (string Instance, JsonElement Frame, DateTime At)? _latest;

        public bool Supported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041);

        public PrivateOverlay(IAppLog appLog, IAxoModBridge bridge, IGameLauncher games, IInstanceManager instances, AppPaths paths,
            McFontLoader fontLoader, OverlayRenderer renderer)
        {
            _appLog = appLog;
            _bridge = bridge;
            _games = games;
            _instances = instances;
            _paths = paths;
            _fontLoader = fontLoader;
            Renderer = renderer;
        }

        internal OverlayRenderer Renderer { get; }

        public void Start()
        {
            _bridge.PrivateOverlay = true;
            _bridge.MessageReceived += onMessage;
            _games.GameExited += instance =>
            {
                lock (_lock)
                {
                    if (_latest?.Instance == instance)
                    {
                        _latest = null;
                    }
                }
            };
        }

        private void onMessage(string instance, string type, JsonElement data)
        {
            if (type != "hud" || data.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var empty = !data.TryGetProperty("cmds", out var commands) || commands.ValueKind != JsonValueKind.Array || commands.GetArrayLength() == 0;
            lock (_lock)
            {
                _latest = empty ? null : (instance, data, DateTime.UtcNow);
                if (empty || _thread != null)
                {
                    return;
                }

                _thread = new Thread(runWindow) { IsBackground = true, Name = "AxoClient privates Overlay" };
                _thread.SetApartmentState(ApartmentState.STA);
                _thread.Start();
            }
        }

        private void runWindow()
        {
            try
            {
                System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
                _window = new OverlayWindow(this, _appLog);
                System.Windows.Forms.Application.Run(_window);
            }
            catch (Exception exception)
            {
                _appLog.Error("Privates Overlay beendet", exception);
            }
        }

        internal Task<(JsonElement Frame, DateTime At, McFont? Font, IntPtr Game)?> Current()
        {
            (string Instance, JsonElement Frame, DateTime At)? latest;
            lock (_lock)
            {
                latest = _latest;
            }
            if (latest is not { } latestFrame || DateTime.UtcNow - latestFrame.At > TimeSpan.FromSeconds(1))
            {
                return Task.FromResult<(JsonElement Frame, DateTime At, McFont? Font, nint Game)?>(null);
            }

            var game = _games.Running.FirstOrDefault(runningGame => runningGame.InstanceId == latestFrame.Instance);
            if (game == null)
            {
                return Task.FromResult<(JsonElement Frame, DateTime At, McFont? Font, nint Game)?>(null);
            }

            lock (_fonts)
            {
                if (!_fonts.TryGetValue(latestFrame.Instance, out var font))
                {
                    _fonts[latestFrame.Instance] = null;
                    _loading.Add(latestFrame.Instance);
                    _ = loadFont(latestFrame.Instance);
                    return Task.FromResult<(JsonElement Frame, DateTime At, McFont? Font, nint Game)?>(null);
                }
                if (_loading.Contains(latestFrame.Instance))
                {
                    return Task.FromResult<(JsonElement Frame, DateTime At, McFont? Font, nint Game)?>(null);
                }

                return Task.FromResult<(JsonElement Frame, DateTime At, McFont? Font, nint Game)?>((latestFrame.Frame, latestFrame.At, font, gameWindow(game.Pid)));
            }
        }

        private readonly HashSet<string> _loading = new();

        private async Task loadFont(string instance)
        {
            McFont? font = null;
            try
            {
                var version = (await _instances.Get(instance)).Minecraft.Version;
                var jar = Path.Combine(_paths.Versions, version, version + ".jar");
                font = await Task.Run(async () => File.Exists(jar) ? await _fontLoader.Load(jar) : null);
                if (font == null)
                {
                    _appLog.Warn("Privates Overlay: Minecraft-Schrift nicht gefunden in " + jar);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _appLog.Warn("Privates Overlay: Minecraft-Schrift nicht lesbar", exception);
            }
            lock (_fonts)
            {
                _fonts[instance] = font;
                _loading.Remove(instance);
            }
        }

        private readonly Dictionary<int, IntPtr> _windows = new();

        private IntPtr gameWindow(int processId)
        {
            if (_windows.TryGetValue(processId, out var known) && Native.IsWindow(known))
            {
                return known;
            }

            try
            {
                using var process = Process.GetProcessById(processId);
                process.Refresh();
                var handle = process.MainWindowHandle;
                if (handle != IntPtr.Zero)
                {
                    _windows[processId] = handle;
                }

                return handle;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                return IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            _bridge.MessageReceived -= onMessage;
            var window = _window;
            if (window != null && window.IsHandleCreated)
            {
                window.BeginInvoke(window.Close);
            }
        }

        private sealed class OverlayWindow : System.Windows.Forms.Form
        {
            private readonly PrivateOverlay _owner;
            private readonly IAppLog _appLog;
            private readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };
            private bool _visible;

            public OverlayWindow(PrivateOverlay owner, IAppLog appLog)
            {
                _owner = owner;
                _appLog = appLog;
                FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                Location = new System.Drawing.Point(-32000, -32000);
                Size = new System.Drawing.Size(1, 1);
                Text = "AxoClient Overlay";
                _timer.Tick += (_, _) => _ = tick();
                _timer.Start();
            }

            protected override bool ShowWithoutActivation => true;

            protected override System.Windows.Forms.CreateParams CreateParams
            {
                get
                {
                    var createParams = base.CreateParams;
                    createParams.ExStyle |= Native.WsExLayered | Native.WsExTransparent | Native.WsExToolWindow | Native.WsExNoActivate | Native.WsExTopMost;
                    return createParams;
                }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                if (!Native.SetWindowDisplayAffinity(Handle, Native.WdaExcludeFromCapture))
                {
                    _appLog.Warn("Privates Overlay: Windows kann das Fenster nicht aus Aufnahmen heraushalten – es bleibt leer");
                    _timer.Stop();
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _timer.Dispose();
                }

                base.Dispose(disposing);
            }

            private (DateTime At, int X, int Y, int W, int H) _shown;

            private async Task tick()
            {
                var current = await _owner.Current();
                if (current is not { } currentFrame || currentFrame.Game == IntPtr.Zero || Native.IsIconic(currentFrame.Game) || !await gameInFront(currentFrame.Game)
                    || !Native.GetClientRect(currentFrame.Game, out var client) || client.Right <= 0 || client.Bottom <= 0)
                {
                    await hide();
                    return;
                }
                var origin = new Native.Point();
                Native.ClientToScreen(currentFrame.Game, ref origin);
                var state = (currentFrame.At, origin.X, origin.Y, client.Right, client.Bottom);
                if (_visible && state == _shown)
                {
                    return;
                }

                _shown = state;
                var image = await _owner.Renderer.Render(currentFrame.Frame, client.Right, client.Bottom, currentFrame.Font);
                if (image == null)
                {
                    await hide();
                    return;
                }
                await present(image.Pixels, origin.X + image.X, origin.Y + image.Y, image.Width, image.Height);
                if (!_visible)
                {
                    Native.ShowWindow(Handle, Native.SwShowNoActivate);
                    _visible = true;
                }
            }

            private Task<bool> gameInFront(IntPtr game)
            {
                var front = Native.GetForegroundWindow();
                return Task.FromResult(front == game || front == Handle);
            }

            private Task hide()
            {
                if (!_visible)
                {
                    return Task.CompletedTask;
                }

                Native.ShowWindow(Handle, Native.SwHide);
                _visible = false;
                _shown = default;
                return Task.CompletedTask;
            }

            private Task present(uint[] pixels, int x, int y, int width, int height)
            {
                var screen = Native.GetDC(IntPtr.Zero);
                var memory = Native.CreateCompatibleDC(screen);
                var bitmapInfo = new Native.BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
                var bitmap = Native.CreateDIBSection(memory, ref bitmapInfo, 0, out var bits, IntPtr.Zero, 0);
                var old = IntPtr.Zero;
                try
                {
                    if (bitmap == IntPtr.Zero || bits == IntPtr.Zero)
                    {
                        return Task.CompletedTask;
                    }

                    Marshal.Copy((int[])(object)pixels, 0, bits, pixels.Length);
                    old = Native.SelectObject(memory, bitmap);
                    var position = new Native.Point { X = x, Y = y };
                    var size = new Native.Size { Width = width, Height = height };
                    var source = new Native.Point();
                    var blend = new Native.BlendFunction { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                    Native.UpdateLayeredWindow(Handle, screen, ref position, ref size, memory, ref source, 0, ref blend, Native.UlwAlpha);
                }
                finally
                {
                    if (old != IntPtr.Zero)
                    {
                        Native.SelectObject(memory, old);
                    }

                    if (bitmap != IntPtr.Zero)
                    {
                        Native.DeleteObject(bitmap);
                    }

                    Native.DeleteDC(memory);
                    Native.ReleaseDC(IntPtr.Zero, screen);
                }

                return Task.CompletedTask;
            }
        }

        private class Native
        {
            public const int WsExLayered = 0x00080000;
            public const int WsExTransparent = 0x00000020;
            public const int WsExToolWindow = 0x00000080;
            public const int WsExNoActivate = 0x08000000;
            public const int WsExTopMost = 0x00000008;
            public const uint WdaExcludeFromCapture = 0x11;
            public const int SwHide = 0;
            public const int SwShowNoActivate = 4;
            public const int UlwAlpha = 2;

            [StructLayout(LayoutKind.Sequential)]
            public struct Point
            {
                public int X;
                public int Y;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct Size
            {
                public int Width;
                public int Height;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct Rect
            {
                public int Left;
                public int Top;
                public int Right;
                public int Bottom;
            }

            [StructLayout(LayoutKind.Sequential, Pack = 1)]
            public struct BlendFunction
            {
                public byte BlendOp;
                public byte BlendFlags;
                public byte SourceConstantAlpha;
                public byte AlphaFormat;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct BitmapInfo
            {
                public int Size;
                public int Width;
                public int Height;
                public short Planes;
                public short BitCount;
                public int Compression;
                public int SizeImage;
                public int XPelsPerMeter;
                public int YPelsPerMeter;
                public int ClrUsed;
                public int ClrImportant;
                public int Colors;
            }

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool IsWindow(IntPtr hWnd);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool IsIconic(IntPtr hWnd);

            [DllImport("user32.dll")]
            public static extern IntPtr GetForegroundWindow();

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool GetClientRect(IntPtr hWnd, out Rect rect);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool ClientToScreen(IntPtr hWnd, ref Point point);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool ShowWindow(IntPtr hWnd, int cmd);

            [DllImport("user32.dll")]
            public static extern IntPtr GetDC(IntPtr hWnd);

            [DllImport("user32.dll")]
            public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

            [DllImport("gdi32.dll")]
            public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

            [DllImport("gdi32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool DeleteDC(IntPtr hdc);

            [DllImport("gdi32.dll")]
            public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

            [DllImport("gdi32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool DeleteObject(IntPtr obj);

            [DllImport("gdi32.dll")]
            public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr hdcDst, ref Point dst, ref Size size, IntPtr hdcSrc, ref Point src,
                int key, ref BlendFunction blend, int flags);
        }
    }
}
