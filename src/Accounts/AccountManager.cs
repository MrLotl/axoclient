using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Accounts;

namespace AxoClient.Accounts
{
    public sealed class AccountManager : IAccountManager
    {
        private readonly ILogRedactor _logRedactor;
        private readonly IJsonStoreFactory _jsonStoreFactory;
        private readonly JsonStore<AccountsDocument> _store;
        private readonly Dictionary<AccountType, IAuthProvider> _providers;
        private readonly IEventHub _events;
        private readonly SemaphoreSlim _sessionLock = new(1, 1);
        private AccountsDocument _doc = new();
        private GameSession? _session;
        private DateTimeOffset _sessionAt;

        public AccountManager(
            AppPaths paths,
            IEnumerable<IAuthProvider> providers,
            IEventHub events,
            ILogRedactor logRedactor,
            IJsonStoreFactory jsonStoreFactory)
        {
            _logRedactor = logRedactor;
            _jsonStoreFactory = jsonStoreFactory;
            _store = _jsonStoreFactory.Create<AccountsDocument>(paths.Fs, paths.AccountsJson);
            _providers = providers.ToDictionary(authProvider => authProvider.Type);
            _events = events;
        }

        public IReadOnlyList<AccountEntry> Accounts => _doc.Accounts;
        public AccountEntry? Active => _doc.Accounts.FirstOrDefault(account => account.Uuid == _doc.Active);

        public bool ActiveNeedsLogin { get; private set; }

        public event Action? Changed;

        public async Task Load()
        {
            _doc = await _store.Load();
            foreach (var account in _doc.Accounts)
            {
                await _logRedactor.RegisterPlayerName(account.Name);
            }

            if (_doc.Active == null || Active == null)
            {
                _doc.Active = _doc.Accounts.FirstOrDefault()?.Uuid;
            }

            ActiveNeedsLogin = Active is { } activeAccount && !await (await provider(activeAccount.Type)).HasStoredLogin(activeAccount.Uuid);
        }

        public async Task<IReadOnlyList<AccountView>> Views() => await _doc.Accounts.ToAsyncEnumerable().Select(async (AccountEntry account, CancellationToken _) => new AccountView(
            account.Uuid, account.Name, account.Type, account.Uuid == _doc.Active, $"/axo/head/{account.Uuid.Replace("-", "")}",
            account.Uuid == _doc.Active ? ActiveNeedsLogin : !await (await provider(account.Type)).HasStoredLogin(account.Uuid))).ToListAsync();

        public async Task<AccountEntry> Login(AccountType type, CancellationToken cancellationToken)
        {
            var session = await (await provider(type)).Login(cancellationToken);
            await _sessionLock.WaitAsync(cancellationToken);
            try
            {
                _doc = await _store.Update(document =>
                {
                    var existing = document.Accounts.FirstOrDefault(account => account.Uuid == session.Uuid);
                    if (existing == null)
                    {
                        document.Accounts.Add(new AccountEntry { Uuid = session.Uuid, Name = session.Name, Type = type });
                    }
                    else
                    {
                        existing.Name = session.Name;
                    }

                    document.Active = session.Uuid;
                    return Task.CompletedTask;
                }, cancellationToken);
                await setSession(session);
                ActiveNeedsLogin = false;
            }
            finally
            {
                _sessionLock.Release();
            }
            await _logRedactor.RegisterPlayerName(session.Name);
            await raiseChanged();
            return Active!;
        }

        public async Task Switch(string uuid, CancellationToken cancellationToken)
        {
            if (_doc.Accounts.All(account => account.Uuid != uuid))
            {
                throw new AxoException("errors.notFound");
            }

            _doc = await _store.Update(document => { document.Active = uuid; return Task.CompletedTask; }, cancellationToken);
            _session = null;
            ActiveNeedsLogin = false;
            try
            {
                await GetSession(cancellationToken);
            }
            catch (AxoException exception) when (exception.Code == "auth.expired")
            {
                ActiveNeedsLogin = true;
            }
            await raiseChanged();
        }

        public async Task Remove(string uuid, CancellationToken cancellationToken)
        {
            var entry = _doc.Accounts.FirstOrDefault(account => account.Uuid == uuid);
            if (entry == null)
            {
                return;
            }

            await (await provider(entry.Type)).SignOut(uuid, cancellationToken);
            _doc = await _store.Update(document =>
            {
                document.Accounts.RemoveAll(account => account.Uuid == uuid);
                if (document.Active == uuid)
                {
                    document.Active = document.Accounts.FirstOrDefault()?.Uuid;
                }

                return Task.CompletedTask;
            }, cancellationToken);
            if (_session?.Uuid == uuid)
            {
                _session = null;
            }

            await raiseChanged();
        }

        public async Task<GameSession> GetSession(CancellationToken cancellationToken, bool forceRefresh = false)
        {
            var active = Active ?? throw new AxoException("auth.noAccount");
            await _sessionLock.WaitAsync(cancellationToken);
            try
            {
                if (!forceRefresh && _session?.Uuid == active.Uuid && DateTimeOffset.UtcNow - _sessionAt < TimeSpan.FromMinutes(10))
                {
                    return _session;
                }

                try
                {
                    var session = await (await provider(active.Type)).Refresh(active.Uuid, cancellationToken);
                    await setSession(session);
                    if (session.Name != active.Name)
                    {
                        _doc = await _store.Update(document =>
                        {
                            if (document.Accounts.FirstOrDefault(account => account.Uuid == session.Uuid) is { } existingAccount)
                            {
                                existingAccount.Name = session.Name;
                            }

                            return Task.CompletedTask;
                        }, cancellationToken);
                        await raiseChanged();
                    }
                    if (ActiveNeedsLogin)
                    {
                        ActiveNeedsLogin = false;
                        await raiseChanged();
                    }
                    return session;
                }
                catch (AxoException exception) when (exception.Code == "auth.expired")
                {
                    ActiveNeedsLogin = true;
                    _events.Publish("notify", new { type = "authExpired", text = new TextRef("notifications.authExpired") });
                    await raiseChanged();
                    throw;
                }
            }
            finally
            {
                _sessionLock.Release();
            }
        }

        public GameSession? CachedSession => _session;

        public async Task UpdateEntry(string uuid, Action<AccountEntry> change)
        {
            _doc = await _store.Update(document =>
            {
                if (document.Accounts.FirstOrDefault(account => account.Uuid == uuid) is { } existingAccount)
                {
                    change(existingAccount);
                }

                return Task.CompletedTask;
            });
            await raiseChanged();
        }

        private Task setSession(GameSession session)
        {
            _session = session;
            _sessionAt = DateTimeOffset.UtcNow;
            return Task.CompletedTask;
        }

        private Task<IAuthProvider> provider(AccountType type) =>
            Task.FromResult(_providers.TryGetValue(type, out var value) ? value : throw new AxoException("auth.failed"));

        private async Task raiseChanged()
        {
            Changed?.Invoke();
            _events.Publish("accounts.changed", await Views());
        }
    }
}
