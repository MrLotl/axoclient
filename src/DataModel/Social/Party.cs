namespace AxoClient.DataModel.Social
{
    public sealed record Party(string Id, string Leader, string? Address, string? Minecraft, List<PartyMember> Members, List<PartyMember> Invited);
}
