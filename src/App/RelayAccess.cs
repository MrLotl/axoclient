using AxoClient.Common;
using AxoClient.Social.Contract;

namespace AxoClient.App
{
    public sealed class RelayAccess : IRelayAccess
    {
        private readonly IAppInfo _appInfo;
        private readonly IOnlineClient _online;

        public RelayAccess(IAppInfo appInfo, IOnlineClient online)
        {
            _appInfo = appInfo;
            _online = online;
        }

        public string BaseUrl => RelaySocket.OverrideUrl ?? _appInfo.ServiceUrl + "/v2";

        // Der Dienst zum Testen auf dem eigenen PC bekommt das echte Token nicht zu sehen, er braucht keines.
        public async Task<string?> Token(CancellationToken cancellationToken)
        {
            if (RelaySocket.OverrideUrl != null)
            {
                return null;
            }

            return _online.CanUse ? await _online.Token(cancellationToken) : throw new AxoException("remote.loginNeeded");
        }
    }
}
