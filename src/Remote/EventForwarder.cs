using System.Collections.Concurrent;
using AxoClient.Common;

namespace AxoClient.Remote
{
    public sealed class EventForwarder : IDisposable
    {
        private readonly IEventHub _events;
        private readonly MessageRouter _router;
        private readonly ConcurrentQueue<object> _lines = new();
        private readonly Timer _timer;
        private readonly bool _notify;

        // "notify" wertet AxoClient selbst aus. Das Server-Programm hat niemanden dafür und gibt es weiter.
        public EventForwarder(IEventHub events, MessageRouter router, int intervalMs = 100, bool notify = false)
        {
            _events = events;
            _router = router;
            _notify = notify;
            _events.Published += onEvent;
            _timer = new Timer(value => _ = flush(), null, TimeSpan.FromMilliseconds(intervalMs), TimeSpan.FromMilliseconds(intervalMs));
        }

        private void onEvent(string type, object? data)
        {
            if (type == "console.line")
            {
                if (data != null && _lines.Count < 5000)
                {
                    _lines.Enqueue(data);
                }

                return;
            }
            if (type == "notify" && !_notify)
            {
                return;
            }

            _router.Emit(type, data);
        }

        private Task flush()
        {
            if (_lines.IsEmpty)
            {
                return Task.CompletedTask;
            }

            var batch = new List<object>();
            while (batch.Count < 2000 && _lines.TryDequeue(out var line))
            {
                batch.Add(line);
            }

            _router.Emit("console.lines", batch);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _events.Published -= onEvent;
            _timer.Dispose();
        }
    }
}
