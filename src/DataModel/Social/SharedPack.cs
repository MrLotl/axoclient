namespace AxoClient.DataModel.Social
{
    /// <summary>Eine geteilte Instanz beim Dienst. <c>Role</c>: <c>owner</c>, <c>invited</c> oder <c>subscribed</c>.</summary>
    public sealed record SharedPack(
        string Id,
        InboxSender Owner,
        string Name,
        int Revision,
        string? Note,
        long Updated,
        string Role,
        int Installed,
        List<SharedPackMember> Members);
}
