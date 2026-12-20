namespace AxoClient.Remote
{
    // Was das Server-Programm über seinen Rechner erzählt. Autostart ist null, wenn der Rechner das nicht unterstützt.
    public sealed record HostInfo(string System, string DefaultFolder, long MemoryMb, string? PublicIp, string? LanIp, bool? Autostart, string Version);

    public sealed record PairResult(string HostId, string Name, string Room, string ClientId, byte[] Secret);

    public sealed record HostFolder(string Name, string Path);

    public sealed record HostFolders(string Path, string? Parent, IReadOnlyList<HostFolder> Folders);
}
