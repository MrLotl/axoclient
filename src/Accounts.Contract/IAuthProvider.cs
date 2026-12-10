using AxoClient.DataModel.Accounts;

namespace AxoClient.Accounts.Contract
{
    public interface IAuthProvider
    {
        AccountType Type { get; }

        Task<GameSession> Login(CancellationToken cancellationToken);

        Task<GameSession> Refresh(string uuid, CancellationToken cancellationToken);

        Task SignOut(string uuid, CancellationToken cancellationToken);

        Task<bool> HasStoredLogin(string uuid);
    }
}
