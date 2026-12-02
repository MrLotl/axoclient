using AxoClient.App.Bridge.Requests;
using AxoClient.Common;
using AxoClient.Social.Contract;

namespace AxoClient.App.Bridge
{
    /// <summary>Nachrichten der UI zu Chat, Gruppe, geteilten Instanzen, Geräten und Meldungen.</summary>
    public class CommunityHandler : BridgeHandler
    {
        private readonly ISocialService _social;
        private readonly IChatManager _chat;
        private readonly IPartyManager _party;
        private readonly ISharedInstanceManager _packs;
        private readonly IDeviceManager _devices;
        private readonly IModerationService _moderation;
        private readonly IReleaseAdmin _releases;

        public CommunityHandler(
            ISocialService social,
            IChatManager chat,
            IPartyManager party,
            ISharedInstanceManager packs,
            IDeviceManager devices,
            IModerationService moderation,
            IReleaseAdmin releases,
            IAppLog appLog,
            ITextHelper textHelper)
            : base(appLog, textHelper)
        {
            _social = social;
            _chat = chat;
            _party = party;
            _packs = packs;
            _devices = devices;
            _moderation = moderation;
            _releases = releases;
        }

        public override void Register(MessageRouter router, MainWindow window)
        {
            router.On<UuidData>("social.profile", async (request, cancellationToken) => await _social.Profile(request.Uuid, cancellationToken));
            router.On<HiddenData>("social.hidden", async (request, _) =>
            {
                await _social.SetHidden(request.Hidden);
                return null;
            });

            // ---- Chat (ohne Freund = Gruppe) ----
            router.On("chat.unread", () => _chat.Unread);
            router.On<ChatLoadData>("chat.load", async (request, cancellationToken) => await _chat.Load(request.Friend, request.Before, cancellationToken));
            router.On<ChatSendData>("chat.send", async (request, cancellationToken) => await _chat.Send(request.Friend, request.Text, cancellationToken));
            router.On<ChatLoadData>("chat.read", async (request, cancellationToken) =>
            {
                await _chat.MarkRead(request.Friend, cancellationToken);
                return null;
            });

            // ---- Gruppe ----
            router.On("party.state", () => _party.Current);
            router.On<UuidListData>("party.invite", async (request, cancellationToken) =>
            {
                await _party.Invite(request.Uuids, cancellationToken);
                return _party.Current;
            });
            router.On<IdData>("party.join", async (request, cancellationToken) =>
            {
                await _party.Join(request.Id, cancellationToken);
                return _party.Current;
            });
            router.On<IdData>("party.decline", async (request, cancellationToken) =>
            {
                await _party.Decline(request.Id, cancellationToken);
                return null;
            });
            router.On("party.leave", async cancellationToken =>
            {
                await _party.Leave(cancellationToken);
                return null;
            });
            router.On<UuidData>("party.kick", async (request, cancellationToken) =>
            {
                await _party.Kick(request.Uuid, cancellationToken);
                return _party.Current;
            });
            router.On<PartyMoveData>("party.move", async (request, cancellationToken) =>
            {
                await _party.Move(request.Address, request.Minecraft, cancellationToken);
                return null;
            });

            // ---- Geteilte Instanzen ----
            router.On("packs.list", async cancellationToken => await _packs.List(cancellationToken));
            router.On<IdData>("packs.hasChanges", async (request, cancellationToken) => await _packs.HasChanges(TextHelper.RequireId(request.Id), cancellationToken));
            router.On<PublishData>("packs.publish", async (request, cancellationToken) =>
            {
                await _packs.Publish(TextHelper.RequireId(request.InstanceId), request.Note, cancellationToken);
                return await _packs.List(cancellationToken);
            });
            router.On<PackInviteData>("packs.invite", async (request, cancellationToken) =>
            {
                await _packs.Invite(request.Id, request.Recipients, cancellationToken);
                return await _packs.List(cancellationToken);
            });
            router.On<PackMemberData>("packs.removeMember", async (request, cancellationToken) =>
            {
                await _packs.RemoveMember(request.Id, request.Uuid, cancellationToken);
                return await _packs.List(cancellationToken);
            });
            router.On<IdData>("packs.unshare", async (request, cancellationToken) =>
            {
                await _packs.Unshare(request.Id, cancellationToken);
                return await _packs.List(cancellationToken);
            });
            router.On<IdData>("packs.subscribe", async (request, cancellationToken) => await _packs.Subscribe(request.Id, cancellationToken));
            router.On<IdData>("packs.update", async (request, cancellationToken) =>
            {
                await _packs.Update(request.Id, cancellationToken);
                return await _packs.List(cancellationToken);
            });

            // ---- Geräte ----
            router.On("devices.list", async cancellationToken => await _devices.List(cancellationToken));
            router.On<IdData>("devices.remove", async (request, cancellationToken) =>
            {
                await _devices.Remove(request.Id, cancellationToken);
                return await _devices.List(cancellationToken);
            });
            router.On("devices.removeOthers", async cancellationToken =>
            {
                await _devices.RemoveOthers(cancellationToken);
                return await _devices.List(cancellationToken);
            });

            // ---- Melden und Moderation (Rollen prüft der Dienst, die UI blendet nur aus) ----
            router.On<ReportData>("moderation.report", async (request, cancellationToken) =>
            {
                await _moderation.Report(request.Uuid, request.Kind, request.Text, cancellationToken);
                return null;
            });
            router.On("moderation.reports", async cancellationToken => await _moderation.Reports(cancellationToken));
            router.On<IdData>("moderation.closeReport", async (request, cancellationToken) =>
            {
                await _moderation.CloseReport(request.Id, cancellationToken);
                return await _moderation.Reports(cancellationToken);
            });
            router.On("moderation.bans", async cancellationToken => await _moderation.Bans(cancellationToken));
            router.On<BanData>("moderation.ban", async (request, cancellationToken) =>
            {
                await _moderation.Ban(request.Uuid, request.Reason, request.Days, cancellationToken);
                return await _moderation.Bans(cancellationToken);
            });
            router.On<UuidData>("moderation.unban", async (request, cancellationToken) =>
            {
                await _moderation.Unban(request.Uuid, cancellationToken);
                return await _moderation.Bans(cancellationToken);
            });
            router.On("moderation.log", async cancellationToken => await _moderation.Log(cancellationToken));

            // ---- Launcher veröffentlichen (nur Besitzer) ----
            router.On("admin.release.state", async cancellationToken => await _releases.State(cancellationToken));
            router.On<ReleaseData>("admin.release.publish", async (request, cancellationToken) =>
            {
                await _releases.Publish(request.Version, request.Channel ?? "", cancellationToken);
                return await _releases.State(cancellationToken);
            });
            router.On<ReleaseData>("admin.release.promote", async (request, cancellationToken) =>
            {
                await _releases.Promote(request.Version, cancellationToken);
                return await _releases.State(cancellationToken);
            });

            // ---- Zwei-Faktor für Admins ----
            router.On("admin.totp.status", async cancellationToken => await _moderation.TotpStatus(cancellationToken));
            router.On("admin.totp.setup", async cancellationToken => await _moderation.TotpSetup(cancellationToken));
            router.On<TotpCodeData>("admin.totp.verify", async (request, cancellationToken) => await _moderation.TotpVerify(request.Code, cancellationToken));
            router.On("admin.totp.end", async cancellationToken =>
            {
                await _moderation.TotpEnd(cancellationToken);
                return await _moderation.TotpStatus(cancellationToken);
            });
            router.On<UuidData>("admin.totp.reset", async (request, cancellationToken) =>
            {
                await _moderation.TotpReset(request.Uuid, cancellationToken);
                return null;
            });
        }
    }
}
