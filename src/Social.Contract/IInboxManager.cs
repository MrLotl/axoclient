using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IInboxManager
    {
        Task SendInstance(string instanceId, IReadOnlyCollection<string> recipients, bool includeServers, bool includeOptions,
        bool includeModLock, CancellationToken cancellationToken);

        Task SendMod(string title, RecipeContent mod, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken);

        Task SendServer(string name, string address, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken);

        Task SendInvite(string address, string? instanceName, string? minecraft, IReadOnlyCollection<string> recipients,
        CancellationToken cancellationToken);

        Task SendScreenshot(string fileName, string imageBase64, DateTimeOffset takenAt, string? instanceName, IReadOnlyCollection<string> recipients,
        CancellationToken cancellationToken);

        Task<ScreenshotPayload> ParseScreenshot(string payload);

        Task<InboxContent> Fetch(string id, CancellationToken cancellationToken);

        Task Discard(string id, CancellationToken cancellationToken);

        Task<string?> Accept(string id, string? targetInstanceId, CancellationToken cancellationToken);
    }
}
