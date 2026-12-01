using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.App.Tray
{
    /// <summary>Knöpfe und Symbol zu einer Benachrichtigung.</summary>
    public sealed class ToastBuilder
    {
        private readonly ISocialService _social;
        private readonly IPartyManager _party;
        private readonly IAppLog _appLog;

        public ToastBuilder(ISocialService social, IPartyManager party, IAppLog appLog)
        {
            _social = social;
            _party = party;
            _appLog = appLog;
        }

        public IReadOnlyList<ToastAction> Actions(NotificationItem item, Action<string> join, Action<string, string?> navigate)
        {
            var uuid = Text(item, "uuid");
            var address = Text(item, "address");
            var party = Text(item, "party");
            return item.Type switch
            {
                "friendRequest" when uuid != null =>
                [
                    new ToastAction("Annehmen", () => run(() => _social.Accept(uuid, CancellationToken.None)), Primary: true),
                    new ToastAction("Ablehnen", () => run(() => _social.Decline(uuid, CancellationToken.None)))
                ],
                "partyInvite" when party != null =>
                [
                    new ToastAction("Beitreten", () => run(() => _party.Join(party, CancellationToken.None)), Primary: true),
                    new ToastAction("Ablehnen", () => run(() => _party.Decline(party, CancellationToken.None)))
                ],
                "invite" or "partyMove" or "friendOnServer" or "friendOpenWorld" when address != null =>
                    [new ToastAction("Beitreten", () => join(address), Primary: true)],
                "chatMessage" => [new ToastAction("Antworten", () => navigate("chat", Text(item, "chat")), Primary: true)],
                "packInvite" or "packUpdate" => [new ToastAction("Ansehen", () => navigate("packs", Text(item, "pack")), Primary: true)],
                "inbox" => [new ToastAction("Ansehen", () => navigate("notifications", null), Primary: true)],
                "launcherUpdate" => [new ToastAction("Installieren", () => navigate("update", null), Primary: true)],
                _ => []
            };
        }

        public TrayIconKind Icon(NotificationItem item) => item.Type switch
        {
            "chatMessage" => TrayIconKind.Chat,
            "launcherUpdate" or "modUpdates" or "modpackUpdates" or "packUpdate" => TrayIconKind.Update,
            "serverCrashed" or "serverPlayerJoined" => TrayIconKind.Server,
            "invite" or "inbox" => TrayIconKind.Mail,
            "packInvite" => TrayIconKind.Grid,
            _ => TrayIconKind.Friends
        };

        /// <summary>Wer hinter der Benachrichtigung steht (für den Kopf), oder <c>null</c>.</summary>
        public string? Sender(NotificationItem item) =>
            Text(item, "uuid") ?? (Text(item, "chat") is { Length: 32 } friend ? friend : null);

        public string? Text(NotificationItem item, string key) => item.Data?.GetValueOrDefault(key)?.ToString() is { Length: > 0 } text ? text : null;

        private void run(Func<Task> work) => _ = Task.Run(async () =>
        {
            try
            {
                await work();
            }
            catch (Exception exception) when (exception is AxoException or HttpRequestException or OperationCanceledException)
            {
                _appLog.Warn("Aktion aus einer Benachrichtigung", exception);
            }
        });
    }
}
