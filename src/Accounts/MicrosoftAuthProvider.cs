using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Accounts;
using CmlLib.Core.Auth;
using CmlLib.Core.Auth.Microsoft;
using CmlLib.Core.Auth.Microsoft.Sessions;
using XboxAuthNet.Game.Accounts;

namespace AxoClient.Accounts
{
    public sealed class MicrosoftAuthProvider : IAuthProvider
    {
        private readonly IAppLog _appLog;
        private readonly IUuidHelper _uuidHelper;
        public const string? ClientId = null;

        private const string StorageKey = "cmllib.accounts";

        private readonly JELoginHandler _login;

        public MicrosoftAuthProvider(HttpClient http, ITokenStore tokens, IAppLog appLog, IUuidHelper uuidHelper)
        {
            _appLog = appLog;
            _uuidHelper = uuidHelper;
            var manager = new JsonXboxGameAccountManager(new TokenStoreJsonStorage(tokens, StorageKey),
                JEGameAccount.FromSessionStorage, xboxGameAccountManagerDefaults());
            var builder = new JELoginHandlerBuilder()
                .WithHttpClient(http)
                .WithAccountManager(manager);
            _login = builder.Build();
        }

        public AccountType Type => AccountType.Microsoft;

        public async Task<GameSession> Login(CancellationToken cancellationToken)
        {
            var account = _login.AccountManager.NewAccount();
            try
            {
                var session = await runOnStaThread(() => _login.AuthenticateInteractively(account, cancellationToken));
                return await toSession(session);
            }
            catch (Exception exception) when (exception is not AxoException)
            {
                throw await translate(exception);
            }
        }

        public async Task<GameSession> Refresh(string uuid, CancellationToken cancellationToken)
        {
            var account = await find(uuid) ?? throw new AxoException("auth.expired");
            try
            {
                return await toSession(await _login.AuthenticateSilently(account, cancellationToken));
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not AxoException)
            {
                _appLog.Warn("Stilles Erneuern der Anmeldung fehlgeschlagen", exception);
                throw exception is HttpRequestException { StatusCode: null } ? new AxoException("errors.offline") : new AxoException("auth.expired");
            }
        }

        public async Task SignOut(string uuid, CancellationToken cancellationToken)
        {
            if (await find(uuid) is { } account)
            {
                await _login.Signout(account, cancellationToken);
            }
        }

        public async Task<bool> HasStoredLogin(string uuid) => await find(uuid) != null;

        private Task<IXboxGameAccount?> find(string uuid)
        {
            var compact = uuid.Replace("-", "");
            return Task.FromResult<IXboxGameAccount?>(_login.AccountManager.GetAccounts().OfType<JEGameAccount>()
                .FirstOrDefault(account => account.Profile?.UUID?.Replace("-", "").Equals(compact, StringComparison.OrdinalIgnoreCase) == true));
        }

        private async Task<GameSession> toSession(MSession session)
        {
            if (string.IsNullOrEmpty(session.UUID) || string.IsNullOrEmpty(session.Username) || string.IsNullOrEmpty(session.AccessToken))
            {
                throw new AxoException("auth.noMinecraft");
            }

            return new GameSession(await _uuidHelper.FormatUuid(session.UUID), session.Username, session.AccessToken, session.Xuid, AccountType.Microsoft);
        }

        private Task<AxoException> translate(Exception exception)
        {
            var message = exception.ToString();
            if (exception is OperationCanceledException || message.Contains("user_canceled", StringComparison.OrdinalIgnoreCase)
                                                 || message.Contains("canceled", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new AxoException("auth.cancelled"));
            }

            if (message.Contains("403") || message.Contains("Invalid app registration", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new AxoException("auth.appNotApproved"));
            }

            if (message.Contains("NOT_FOUND") || message.Contains("does not own", StringComparison.OrdinalIgnoreCase)
                                              || message.Contains("2148916233") || message.Contains("404"))
            {
                return Task.FromResult(new AxoException("auth.noMinecraft"));
            }

            if (exception is HttpRequestException { StatusCode: null })
            {
                return Task.FromResult(new AxoException("errors.offline"));
            }

            _appLog.Error("Microsoft-Anmeldung fehlgeschlagen", exception);
            return Task.FromResult(new AxoException("auth.failed", inner: exception));
        }

        private System.Text.Json.JsonSerializerOptions xboxGameAccountManagerDefaults() => new()
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };

        private Task<T> runOnStaThread<T>(Func<Task<T>> work)
        {
            var completionSource = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() => {
                _ = handle();

                async Task handle()
                {
                    try
                    {
                        var context = new StaSynchronizationContext();
                        SynchronizationContext.SetSynchronizationContext(context);
                        var task = work();
                        _ = task.ContinueWith(value => _ = context.Complete(), TaskScheduler.Default);
                        await context.RunUntilComplete();
                        completionSource.TrySetResult(await task);
                    }
                    catch (Exception exception)
                    {
                        completionSource.TrySetException(exception);
                    }
                }
            })
            { IsBackground = true, Name = "MicrosoftLogin" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return completionSource.Task;
        }

        private sealed class StaSynchronizationContext : SynchronizationContext
        {
            private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback, object?)> _queue = new();

            public override void Post(SendOrPostCallback d, object? state) => _queue.TryAdd((d, state));

            public override void Send(SendOrPostCallback d, object? state) => d(state);

            public Task Complete()
            {
                _queue.CompleteAdding();
                return Task.CompletedTask;
            }

            public Task RunUntilComplete()
            {
                foreach (var (callback, state) in _queue.GetConsumingEnumerable())
                {
                    callback(state);
                }

                return Task.CompletedTask;
            }
        }
    }
}
