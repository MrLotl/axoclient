namespace AxoClient.DataModel.Social
{
    /// <summary>Ein Abonnent aus Sicht des Hosts: <c>invited</c> oder <c>subscribed</c> und die installierte Fassung.</summary>
    public sealed record SharedPackMember(string Uuid, string Name, string State, int Revision);
}
