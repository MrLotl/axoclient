namespace AxoClient.DataModel.Social
{
    /// <summary>Ungelesene Nachrichten je Freund (UUID) und in der Gruppe.</summary>
    public sealed record UnreadChats(Dictionary<string, int> Friends, int Party);
}
