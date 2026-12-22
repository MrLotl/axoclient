using System.Security.Cryptography;
using System.Text;

namespace AxoClient.Common
{
    public static class ProtocolHashes
    {
        // Gleiche UUID, die ein Server im Offline-Modus für einen Namen bildet (Version 3 aus "OfflinePlayer:<Name>").
        public static string OfflineUuid(string name)
        {
            var hash = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
            hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
            hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
            var hex = Convert.ToHexStringLower(hash);
            return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
        }

        // Antwort auf Sec-WebSocket-Key (RFC 6455).
        public static string WebSocketAccept(string key) =>
            Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
    }
}
