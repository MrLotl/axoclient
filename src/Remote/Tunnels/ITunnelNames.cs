namespace AxoClient.Remote.Tunnels
{
    // Namen wie lukas.play.axoclient.app, deren Server nur über AxoClient erreichbar ist.
    public interface ITunnelNames
    {
        // null: Der Name steht normal im DNS, oder es gibt ihn nicht.
        Task<string?> Resolve(string name, CancellationToken cancellationToken);
    }
}
