using System.Drawing;
using System.Runtime.InteropServices;

namespace AxoClient.App.Tray
{
    /// <summary>Stapelt Benachrichtigungen unten rechts; höchstens drei gleichzeitig, die älteste geht zuerst. Nur auf dem Tray-Thread benutzen.</summary>
    public sealed class ToastStack
    {
        private const int MaxVisible = 3;
        private const int Gap = 10;
        private readonly List<ToastWindow> _toasts = [];

        public void Show(ToastWindow toast)
        {
            if (!allowed())
            {
                toast.Dispose();
                return;
            }

            toast.Gone += remove;
            _toasts.Add(toast);
            if (_toasts.Count > MaxVisible)
            {
                _toasts[0].Dismiss();
            }

            arrange();
        }

        public void Clear()
        {
            foreach (var toast in _toasts.ToList())
            {
                toast.Dismiss();
            }
        }

        private void remove(ToastWindow toast)
        {
            _toasts.Remove(toast);
            toast.Dispose();
            arrange();
        }

        private void arrange()
        {
            var area = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1040);
            var offset = Gap + 4;
            foreach (var toast in Enumerable.Reverse(_toasts))
            {
                toast.Place(area, offset);
                offset += toast.ToastHeight + Gap;
            }
        }

        /// <summary>Nicht über Vollbildspiele, Präsentationen oder den Sperrbildschirm.</summary>
        private bool allowed() => SHQueryUserNotificationState(out var state) != 0 || state is not (1 or 3 or 4);

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int state);
    }
}
