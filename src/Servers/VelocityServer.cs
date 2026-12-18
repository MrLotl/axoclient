using AxoClient.Common;
using AxoClient.DataModel.Servers;
using AxoClient.Game.Contract;

namespace AxoClient.Servers
{
    public sealed class VelocityServer : PaperProjectServer
    {
        public VelocityServer(IApiClient api, IGameVersionHelper gameVersionHelper)
            : base(api, "velocity", gameVersionHelper)
        {
        }

        public override ServerSoftware Type => ServerSoftware.Velocity;
        public override bool IsProxy => true;

        protected override Task<int> FallbackJava(string version)
        {
            return Task.FromResult(int.TryParse(version.Split('.')[0], out var major) && major >= 4 ? 25 : 21);
        }
    }
}
