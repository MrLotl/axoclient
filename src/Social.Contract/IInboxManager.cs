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

        /// <summary>Screenshot verschicken: <paramref name="imageBase64"/> ist ein (von der UI verkleinertes) JPEG oder PNG.</summary>
        Task SendScreenshot(string fileName, string imageBase64, DateTimeOffset takenAt, string? instanceName, IReadOnlyCollection<string> recipients,
        CancellationToken cancellationToken);

        /// <summary>Inhalt eines Screenshot-Pakets lesen.</summary>
        ScreenshotPayload ParseScreenshot(string payload);

        /// <summary>Paket laden und entschlüsseln; nur, was der Absender nachweislich unterschrieben hat.</summary>
        Task<InboxContent> Fetch(string id, CancellationToken cancellationToken);

        Task Discard(string id, CancellationToken cancellationToken);

        /// <summary>Paket annehmen: Instanz anlegen, Mod installieren oder Server eintragen.</summary>
        Task<string?> Accept(string id, string? targetInstanceId, CancellationToken cancellationToken);
    }
}
