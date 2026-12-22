using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Accounts;

namespace AxoClient.Accounts
{
    public sealed class DevAuthProvider : IAuthProvider, IDevAuthProvider
    {
        private readonly ITextHelper _textHelper;
        public DevAuthProvider(ITextHelper textHelper)
        {
            _textHelper = textHelper;
        }

        public bool Enabled => Environment.GetEnvironmentVariable("AXOCLIENT_DEV") == "1";

        public AccountType Type => AccountType.Dev;

        public string PendingName { get; set; } = "Entwickler";

        public Task<GameSession> Login(CancellationToken cancellationToken)
        {
            if (!Enabled)
            {
                return Task.FromException<GameSession>(new AxoException("auth.failed"));
            }

            var name = _textHelper.Clean(PendingName, 16);
            return Task.FromResult(new GameSession(ProtocolHashes.OfflineUuid(name), name, "0", null, AccountType.Dev));
        }

        public Task<GameSession> Refresh(string uuid, CancellationToken cancellationToken) =>
            Task.FromException<GameSession>(new AxoException("auth.expired"));

        public Task SignOut(string uuid, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> HasStoredLogin(string uuid) => Task.FromResult(Enabled);
    }
}
