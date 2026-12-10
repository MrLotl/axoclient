using AxoClient.App.Bridge.Requests;
using AxoClient.Common;
using AxoClient.Content.Contract;

namespace AxoClient.App.Bridge
{
    public class ShaderOptionsHandler : BridgeHandler
    {
        private readonly IShaderOptionsManager _shaders;

        public ShaderOptionsHandler(IShaderOptionsManager shaders, IAppLog appLog, ITextHelper textHelper)
            : base(appLog, textHelper)
        {
            _shaders = shaders;
        }

        public override void Register(MessageRouter router, MainWindow window)
        {
            router.On<IdData>("shaderOptions.list", async (request, _) => await _shaders.List(request.Id));

            router.On<ShaderPackData>("shaderOptions.read", async (request, _) => await _shaders.Read(request.Id, request.File));

            router.On<ShaderOptionsSaveData>("shaderOptions.save", async (request, _) =>
                await _shaders.Save(request.Id, request.File, request.Values, request.Version));
        }
    }
}
