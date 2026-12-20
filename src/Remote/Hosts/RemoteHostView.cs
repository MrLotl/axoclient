using AxoClient.Common;

namespace AxoClient.Remote.Hosts
{
    public sealed record RemoteHostView(
        string Id,
        string Name,
        bool Online,
        TextRef? Problem,
        string? Address,
        string? CustomAddress,
        HostInfo? Info);
}
