using System.Net;
using System.Net.Sockets;

namespace AxoClient.Servers.Contract
{
    public static class ServerNetwork
    {
        // Adresse dieses PCs im Heimnetz. Das Verbinden eines UDP-Sockets sendet nichts, es wählt nur die passende Netzwerkkarte.
        public static string? LanAddress()
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect("192.0.2.1", 9);
                return socket.LocalEndPoint is IPEndPoint { Address: var address } && !IPAddress.IsLoopback(address) ? address.ToString() : null;
            }
            catch (SocketException)
            {
                return null;
            }
        }
    }
}
