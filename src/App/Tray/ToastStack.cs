using System.Drawing;
using System.Runtime.InteropServices;

namespace AxoClient.App.Tray
{
    public sealed class ToastStack
    {
        private const int MaxVisible = 3;
        private const int Gap = 10;
        private readonly List<ToastWindow> _toasts = [];

        public async Task Show(ToastWindow toast)
        {
            if (!await allowed())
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

            await arrange();
        }

        public Task Clear()
        {
            foreach (var toast in _toasts.ToList())
            {
                toast.Dismiss();
            }

            return Task.CompletedTask;
        }

        private void remove(ToastWindow toast)
        {
            _ = handle();

            async Task handle()
            {
                _toasts.Remove(toast);
                toast.Dispose();
                await arrange();
            }
        }

        private async Task arrange()
        {
            var area = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1040);
            var offset = Gap + 4;
            foreach (var toast in Enumerable.Reverse(_toasts))
            {
                await toast.Place(area, offset);
                offset += toast.ToastHeight + Gap;
            }
        }

        private Task<bool> allowed() => Task.FromResult(SHQueryUserNotificationState(out var state) != 0 || state is not (1 or 3 or 4));

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int state);
    }
}
