using AxoClient.DataModel.Servers;

namespace AxoClient.App
{
    // Namen wie lukas.play.axoclient.app für die eigenen Minecraft-Server, auf diesem PC und auf gekoppelten Rechnern.
    public interface IServerNames
    {
        Task Start();

        Task<ServerNameList> List(CancellationToken cancellationToken);

        Task<ServerName> Set(string serverId, string name, CancellationToken cancellationToken);

        Task Release(string serverId, CancellationToken cancellationToken);
    }
}
