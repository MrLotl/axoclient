using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.App.Tray
{
    public sealed class ToastBuilder
    {
        private readonly ISocialManager _social;
        private readonly IPartyManager _party;
        private readonly IAppLog _appLog;

        public ToastBuilder(ISocialManager social, IPartyManager party, IAppLog appLog)
        {
            _social = social;
            _party = party;
            _appLog = appLog;
        }

        public async Task<IReadOnlyList<ToastAction>> Actions(NotificationItem item, Action<string> join, Action<string, string?> navigate)
        {
            var uuid = await Text(item, "uuid");
            var address = await Text(item, "address");
            var party = await Text(item, "party");
            return item.Type switch
            {
                "friendRequest" when uuid != null =>
                [
                    new ToastAction("Annehmen", async () => await run(() => _social.Accept(uuid, CancellationToken.None)), Primary: true),
                    new ToastAction("Ablehnen", async () => await run(() => _social.Decline(uuid, CancellationToken.None)))
                ],
                "partyInvite" when party != null =>
                [
                    new ToastAction("Beitreten", async () => await run(() => _party.Join(party, CancellationToken.None)), Primary: true),
                    new ToastAction("Ablehnen", async () => await run(() => _party.Decline(party, CancellationToken.None)))
                ],
                "invite" or "partyMove" or "friendOnServer" or "friendOpenWorld" when address != null =>
                    [new ToastAction("Beitreten", () => { join(address); return Task.CompletedTask; }, Primary: true)],
                "chatMessage" => [new ToastAction("Antworten", async () => navigate("chat", await Text(item, "chat")), Primary: true)],
                "packInvite" or "packUpdate" => [new ToastAction("Ansehen", async () => navigate("packs", await Text(item, "pack")), Primary: true)],
                "inbox" => [new ToastAction("Ansehen", () => { navigate("notifications", null); return Task.CompletedTask; }, Primary: true)],
                "launcherUpdate" => [new ToastAction("Installieren", () => { navigate("update", null); return Task.CompletedTask; }, Primary: true)],
                _ => []
            };
        }

        public Task<TrayIconKind> Icon(NotificationItem item) => Task.FromResult(item.Type switch
        {
            "chatMessage" => TrayIconKind.Chat,
            "launcherUpdate" or "modUpdates" or "modpackUpdates" or "packUpdate" => TrayIconKind.Update,
            "serverCrashed" or "serverPlayerJoined" => TrayIconKind.Server,
            "invite" or "inbox" => TrayIconKind.Mail,
            "packInvite" => TrayIconKind.Grid,
            _ => TrayIconKind.Friends
        });

        public async Task<string?> Sender(NotificationItem item) =>
            await Text(item, "uuid") ?? (await Text(item, "chat") is { Length: 32 } friend ? friend : null);

        public Task<string?> Text(NotificationItem item, string key) => Task.FromResult(item.Data?.GetValueOrDefault(key)?.ToString() is { Length: > 0 } text ? text : null);

        private Task run(Func<Task> work)
        {
            _ = Task.Run(async () =>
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
            return Task.CompletedTask;
        }
    }
}
