using System.Runtime.InteropServices;
using AxoClient.Common;

namespace AxoClient.App.Shell
{
    public sealed class TaskbarProgress : IDisposable
    {
        private const int NoProgress = 0;
        private const int Indeterminate = 1;
        private const int Normal = 2;
        private readonly IJobManager _jobs;
        private readonly IEventHub _events;
        private readonly IAppLog _appLog;
        private readonly Lock _lock = new();
        private Func<Func<Task>, Task>? _invoke;
        private Func<IntPtr>? _window;
        private ITaskbarList3? _taskbar;
        private DateTime _lastUpdate;
        private bool _scheduled;

        public TaskbarProgress(IJobManager jobs, IEventHub events, IAppLog appLog)
        {
            _jobs = jobs;
            _events = events;
            _appLog = appLog;
        }

        public Task Start(Func<Func<Task>, Task> invoke, Func<IntPtr> window)
        {
            _invoke = invoke;
            _window = window;
            _events.Published += onEvent;
            return Task.CompletedTask;
        }

        public void Dispose() => _events.Published -= onEvent;

        private void onEvent(string type, object? data)
        {
            _ = handle();

            async Task handle()
            {
                if (type == "job.changed")
                {
                    await schedule();
                }
            }
        }

        private Task schedule()
        {
            TimeSpan wait;
            lock (_lock)
            {
                if (_scheduled)
                {
                    return Task.CompletedTask;
                }

                _scheduled = true;
                wait = TimeSpan.FromMilliseconds(200) - (DateTime.UtcNow - _lastUpdate);
            }

            _ = Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero).ContinueWith(_ =>
            {
                lock (_lock)
                {
                    _scheduled = false;
                    _lastUpdate = DateTime.UtcNow;
                }

                if (_invoke != null)
                {
                    _ = _invoke(async () =>
                    {
                        await update();
                        return;
                    });
                }
            }, TaskScheduler.Default);
            return Task.CompletedTask;
        }

        private Task update()
        {
            var window = _window?.Invoke() ?? IntPtr.Zero;
            if (window == IntPtr.Zero)
            {
                return Task.CompletedTask;
            }

            try
            {
                if (_taskbar == null)
                {
                    _taskbar = (ITaskbarList3)new TaskbarList();
                    _taskbar.HrInit();
                }

                var running = _jobs.Active;
                var known = running.Where(job => job.Progress != null).Select(job => Math.Clamp(job.Progress!.Value, 0, 1)).ToList();
                if (running.Count == 0)
                {
                    _taskbar.SetProgressState(window, NoProgress);
                }
                else if (known.Count == 0)
                {
                    _taskbar.SetProgressState(window, Indeterminate);
                }
                else
                {
                    _taskbar.SetProgressState(window, Normal);
                    _taskbar.SetProgressValue(window, (ulong)(known.Average() * 1000), 1000);
                }
            }
            catch (Exception exception) when (exception is COMException or InvalidCastException)
            {
                _appLog.Info($"Fortschritt in der Taskleiste: {exception.Message}");
                Dispose();
            }
            return Task.CompletedTask;
        }

        [ComImport, Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
        private class TaskbarList;

        [ComImport, Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarList3
        {
            void HrInit();

            void AddTab(IntPtr window);

            void DeleteTab(IntPtr window);

            void ActivateTab(IntPtr window);

            void SetActiveAlt(IntPtr window);

            void MarkFullscreenWindow(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);

            void SetProgressValue(IntPtr window, ulong completed, ulong total);

            void SetProgressState(IntPtr window, int state);
        }
    }
}
