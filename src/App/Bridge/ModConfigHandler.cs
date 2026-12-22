using AxoClient.App.Bridge.Requests;
using AxoClient.Common;
using AxoClient.Content.Contract;

namespace AxoClient.App.Bridge
{
    public class ModConfigHandler : BridgeHandler
    {
        private readonly IModConfigManager _configs;

        public ModConfigHandler(IModConfigManager configs, IAppLog appLog, ITextHelper textHelper)
            : base(appLog, textHelper)
        {
            _configs = configs;
        }

        public override void Register(MessageRouter router, MainWindow window)
        {
            router.On<IdData>("modConfig.list", async (request, cancellationToken) => await _configs.List(request.Id, cancellationToken));

            router.On<ModConfigFileData>("modConfig.read", async (request, _) => await _configs.Read(request.Id, request.Path));

            router.On<ModConfigSaveData>("modConfig.save", async (request, _) =>
                await _configs.Save(request.Id, request.Path, request.Text, request.Version));

            router.On<ModConfigFileData>("modConfig.backups", (request, _) => Task.FromResult<object?>(_configs.Backups(request.Id, request.Path)));

            router.On<ModConfigRestoreData>("modConfig.restore", async (request, _) =>
                await _configs.Restore(request.Id, request.Path, request.Backup));

            router.On<ModConfigSearchData>("modConfig.search", async (request, cancellationToken) =>
                await _configs.Search(request.Id, request.Query, cancellationToken));

            router.On<ModConfigFileData>("modConfig.reveal", (request, _) =>
            {
                OpenInExplorer(_configs.FullPath(request.Id, request.Path));
                return Task.FromResult<object?>(null);
            });
        }
    }
}
