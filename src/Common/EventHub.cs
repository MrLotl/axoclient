namespace AxoClient.Common
{
    public sealed class EventHub : IEventHub
    {
        private readonly IAppLog _appLog;
        public event Action<string, object?>? Published;

        public EventHub(IAppLog appLog)
        {
            _appLog = appLog;
        }

        public bool TryPublish(string type, object? data = null)
        {
            try
            {
                Published?.Invoke(type, data);
                return true;
            }
            catch (Exception exception)
            {
                _appLog.Error($"Ereignis {type} konnte nicht zugestellt werden", exception);
                return false;
            }
        }

        public void Publish(string type, object? data = null)
        {
            try
            {
                Published?.Invoke(type, data);
            }
            catch (Exception exception)
            {
                _appLog.Error($"Ereignis {type} konnte nicht zugestellt werden", exception);
            }
        }
    }
}
