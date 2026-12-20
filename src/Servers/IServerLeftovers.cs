namespace AxoClient.Servers
{
    // Findet Server-Prozesse, die ein früheres, abgestürztes oder hart beendetes AxoClient zurückgelassen hat.
    public interface IServerLeftovers
    {
        Task<IReadOnlyList<int>> Find(string serverDirectory);

        Task Stop(IReadOnlyList<int> processIds, TimeSpan grace, CancellationToken cancellationToken = default);

        Task<bool> IsWorldLocked(string dataDirectory);
    }
}
