using AxoClient.DataModel.Accounts;

namespace AxoClient.Accounts.Contract
{
    public interface IAccountManager
    {
        IReadOnlyList<AccountEntry> Accounts { get; }

        AccountEntry? Active { get; }

        bool ActiveNeedsLogin { get; }

        event Action? Changed;

        Task Load();

        Task<IReadOnlyList<AccountView>> Views();

        Task<AccountEntry> Login(AccountType type, CancellationToken cancellationToken);

        Task Switch(string uuid, CancellationToken cancellationToken);

        Task Remove(string uuid, CancellationToken cancellationToken);

        Task<GameSession> GetSession(CancellationToken cancellationToken, bool forceRefresh = false);

        GameSession? CachedSession { get; }

        Task UpdateEntry(string uuid, Action<AccountEntry> change);
    }
}
