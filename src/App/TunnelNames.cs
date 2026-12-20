using System.Collections.Concurrent;
using AxoClient.Common;
using AxoClient.Remote.Tunnels;
using AxoClient.Social.Contract;

namespace AxoClient.App
{
    public sealed class TunnelNames : ITunnelNames
    {
        private static readonly TimeSpan _valid = TimeSpan.FromSeconds(30);
        private readonly IOnlineClient _online;
        private readonly ConcurrentDictionary<string, (string? Address, DateTimeOffset Until)> _known = new();

        public TunnelNames(IOnlineClient online)
        {
            _online = online;
        }

        private sealed record Answer(string? Tunnel);

        public async Task<string?> Resolve(string name, CancellationToken cancellationToken)
        {
            if (_known.TryGetValue(name, out var known) && known.Until > DateTimeOffset.UtcNow)
            {
                return known.Address;
            }

            if (!_online.CanUse)
            {
                return null;
            }

            string? address = null;
            try
            {
                address = (await _online.Send<Answer>(HttpMethod.Get, "/names/" + Uri.EscapeDataString(name), cancellationToken: cancellationToken))?.Tunnel;
            }
            catch (AxoException)
            {
                // Dann bleibt der Versuch, den Minecraft mit dem Namen selbst macht.
            }

            _known[name] = (address, DateTimeOffset.UtcNow + _valid);
            return address;
        }
    }
}
