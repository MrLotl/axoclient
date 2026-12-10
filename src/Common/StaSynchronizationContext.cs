using System.Collections.Concurrent;

namespace AxoClient.Common
{
    public sealed class StaSynchronizationContext : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();
        private volatile bool _detached;

        public override void Post(SendOrPostCallback d, object? state)
        {
            if (!_detached)
            {
                try
                {
                    _queue.Add((d, state));
                    return;
                }
                catch (InvalidOperationException)
                {
                }
            }

            ThreadPool.QueueUserWorkItem(callbackState => d(callbackState), state);
        }

        public override void Send(SendOrPostCallback d, object? state) => d(state);

        public Task Complete()
        {
            _queue.CompleteAdding();
            return Task.CompletedTask;
        }

        public Task Detach()
        {
            _detached = true;
            _queue.CompleteAdding();
            while (_queue.TryTake(out var item))
            {
                ThreadPool.QueueUserWorkItem(callbackState => item.Callback(callbackState), item.State);
            }

            SetSynchronizationContext(null);
            return Task.CompletedTask;
        }

        public void RunUntilComplete()
        {
            foreach (var (callback, state) in _queue.GetConsumingEnumerable())
            {
                callback(state);
            }
        }
    }
}
