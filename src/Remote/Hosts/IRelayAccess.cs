namespace AxoClient.Remote.Hosts
{
    // Wohin sich AxoClient verbindet und womit es sich beim AxoClient-Dienst ausweist.
    public interface IRelayAccess
    {
        string BaseUrl { get; }

        Task<string?> Token(CancellationToken cancellationToken);
    }
}
