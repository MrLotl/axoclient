using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Accounts;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Checks
{
    public sealed class AccountCheck : LaunchCheck
    {
        private readonly IAccountManager _accounts;

        public AccountCheck(IAccountManager accounts)
        {
            _accounts = accounts;
        }

        public override string Id => "account";
        public override LaunchPhase Phase => LaunchPhase.Environment;

        public override async Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken)
        {
            if (_accounts.Active == null)
            {
                return [new CheckResult(Id, Severity.Blocker, new TextRef("pipeline.account.none"),
                    [new CheckAction("login", new TextRef("pipeline.action.login"), login, true)], CanSilence: false)];
            }

            try
            {
                context.Session = await _accounts.GetSession(cancellationToken);
                return [await Ok()];
            }
            catch (AxoException exception) when (exception.Code == "errors.offline")
            {
                context.Session = _accounts.CachedSession;
                context.Offline = true;
                return context.Session != null
                    ? [await Ok()]
                    : [new CheckResult(Id, Severity.Blocker, new TextRef("pipeline.account.offlineNoSession"),
                        [new CheckAction("retry", new TextRef("pipeline.action.retry"), (_, _) => Task.CompletedTask, true)], CanSilence: false)];
            }
            catch (AxoException exception) when (exception.Code == "auth.expired")
            {
                return [new CheckResult(Id, Severity.Blocker, new TextRef("pipeline.account.expired"),
                    [new CheckAction("login", new TextRef("pipeline.action.login"), login, true)], CanSilence: false)];
            }
        }

        private async Task login(LaunchContext context, JobContext job)
        {
            var type = _accounts.Active?.Type ?? AccountType.Microsoft;
            await _accounts.Login(type, job.Token);
            context.Session = await _accounts.GetSession(job.Token);
        }
    }
}
