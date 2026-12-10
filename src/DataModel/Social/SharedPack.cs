namespace AxoClient.DataModel.Social
{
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
