namespace AxoClient.Common
{
    public interface IEventHub
    {
        event Action<string, object?>? Published;

        Task<bool> TryPublish(string type, object? data = null);

        void Publish(string type, object? data = null);
    }
}
