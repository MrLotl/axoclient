namespace AxoClient.DataModel.Social
{
    /// <summary>Die eigene Gruppe. <c>Address</c>: Server, auf den der Anführer zuletzt geholt hat.</summary>
    public sealed record Party(string Id, string Leader, string? Address, string? Minecraft, List<PartyMember> Members, List<PartyMember> Invited);
}
