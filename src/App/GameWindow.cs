using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AxoClient.App
{
    public partial class GameWindow
    {
        private const int SwMaximize = 3;
        private const int SwRestore = 9;

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool ShowWindow(IntPtr hWnd, int cmd);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool IsWindowVisible(IntPtr hWnd);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool IsZoomed(IntPtr hWnd);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool IsIconic(IntPtr hWnd);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetForegroundWindow(IntPtr hWnd);

        public void Focus(int processId)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                var handle = process.MainWindowHandle;
                if (handle != IntPtr.Zero)
                {
                    if (IsIconic(handle))
                    {
                        ShowWindow(handle, SwRestore);
                    }

                    SetForegroundWindow(handle);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
            }
        }

        public void MaximizeWhenShown(int processId)
        {
            _ = Task.Run(() => maximize(processId));
        }

        private async Task maximize(int processId)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                var until = DateTime.UtcNow.AddMinutes(3);
                var maximized = 0;
                while (DateTime.UtcNow < until && !process.HasExited)
                {
                    await Task.Delay(250).ConfigureAwait(false);
                    process.Refresh();
                    var handle = process.MainWindowHandle;
                    if (handle == IntPtr.Zero || !IsWindowVisible(handle))
                    {
                        continue;
                    }

                    if (!IsZoomed(handle))
                    {
                        ShowWindow(handle, SwMaximize);
                    }
                    if (++maximized >= 8)
                    {
                        return;
                    }
                }
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        }
    }
}
