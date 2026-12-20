namespace AxoClient.DataModel.Servers
{
    // Name eines Servers im Internet, z. B. lukas.play.axoclient.app
    public sealed record ServerName(string Server, string Name, string Address, string Ip, int Port);

    public sealed record ServerNameList(bool Available, string? Domain, int Max, IReadOnlyList<ServerName> Names)
    {
        public static ServerNameList None { get; } = new(false, null, 0, []);
    }
}
