namespace AxoClient.DataModel.Social
{
    public sealed record UnreadChats(Dictionary<string, int> Friends, int Party);
}
