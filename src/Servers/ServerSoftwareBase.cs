using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Game.Contract;
using AxoClient.Servers.Contract;

namespace AxoClient.Servers
{
    public abstract class ServerSoftwareBase : IServerSoftware
    {
        private readonly IGameVersionHelper _gameVersionHelper;

        protected ServerSoftwareBase(IGameVersionHelper gameVersionHelper)
        {
            _gameVersionHelper = gameVersionHelper;
        }

        public abstract ServerSoftware Type { get; }

        public virtual bool IsProxy => false;

        public abstract Task<IReadOnlyList<ServerVersionInfo>> ListVersions(CancellationToken cancellationToken);

        public abstract Task<DownloadRequest> ResolveJar(string version, string targetPath, CancellationToken cancellationToken);

        public virtual Task<int> RequiredJava(string version)
        {
            var java = _gameVersionHelper.RequiredJava(version);
            return Task.FromResult(java == 16 ? 17 : java);
        }
    }
}
