namespace AxoClient.Integrations.Contract
{
    public interface IDiscordIntegration : IDisposable
    {
        event Action<string, string?>? JoinRequested;

        void Start();
    }
}
