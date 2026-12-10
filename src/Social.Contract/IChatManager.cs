using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IChatManager
    {
        UnreadChats Unread { get; }

        Task<ChatPage> Load(string? friend, long? before, CancellationToken cancellationToken);

        Task<ChatMessage> Send(string? friend, string text, CancellationToken cancellationToken);

        Task MarkRead(string? friend, CancellationToken cancellationToken);

        Task<IReadOnlyList<object>> Evidence(string friend, CancellationToken cancellationToken);
    }
}
