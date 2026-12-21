using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using AxoClient.Common;
using AxoClient.DataModel.Servers;

namespace AxoClient.App
{
    // Unter welcher IP und welchem Port ein Server auf einem entfernten Rechner im Internet steht. Fehlt etwas, sagt die Ausnahme, was zu tun ist.
    public static class ServerEndpoint
    {
        public static IPEndPoint Of(JsonObject server, RemoteHostView host)
        {
            var port = server["port"]!.GetValue<int>();

            // Eine selbst eingetragene Adresse geht vor. Ist sie ein Name, zeigt er ohnehin auf denselben Rechner.
            if (IPEndPoint.TryParse(host.CustomAddress ?? "", out var custom) && custom.AddressFamily == AddressFamily.InterNetwork)
            {
                return custom.Port == 0 ? new IPEndPoint(custom.Address, port) : custom;
            }

            return IPAddress.TryParse(host.Info?.PublicIp, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork
                ? new IPEndPoint(ip, port)
                : throw new AxoException("serverNames.noIpv4");
        }
    }
}
