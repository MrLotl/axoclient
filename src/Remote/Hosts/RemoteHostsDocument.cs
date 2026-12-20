using AxoClient.Common;

namespace AxoClient.Remote.Hosts
{
    // Die Geheimnisse der Rechner stehen nicht hier, sondern verschlüsselt im Token-Speicher.
    public sealed class RemoteHostsDocument : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public List<RemoteHostEntry> Hosts { get; set; } = [];
    }

    public sealed class RemoteHostEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Address { get; set; }
        public string Room { get; set; } = "";
        public string ClientId { get; set; } = "";
    }
}
