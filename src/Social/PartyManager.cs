using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Instances.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    public sealed class PartyManager : IPartyManager
    {
        private readonly IOnlineClient _client;
        private readonly ISocialManager _social;
        private readonly IServerPing _serverPing;
        private readonly IUuidHelper _uuidHelper;
        private readonly IEventHub _events;
        private readonly ITextHelper _textHelper;

        public PartyManager(
            IOnlineClient client,
            ISocialManager social,
            IServerPing serverPing,
            IUuidHelper uuidHelper,
            IEventHub events,
            ITextHelper textHelper)
        {
            _client = client;
            _social = social;
            _serverPing = serverPing;
            _uuidHelper = uuidHelper;
            _events = events;
            _textHelper = textHelper;
            social.Synced += sync => _ = set(sync.Party);
            social.Reset += () => _ = set(null);
        }

        public Party? Current { get; private set; }

        public async Task Invite(IReadOnlyCollection<string> uuids, CancellationToken cancellationToken)
        {
            if (uuids.Count == 0)
            {
                throw new AxoException("inbox.noRecipients");
            }

            if (Current == null)
            {
                await set(await _client.Send<Party>(HttpMethod.Post, "/party", new { }, cancellationToken));
            }

            foreach (var uuid in uuids)
            {
                await set(await _client.Send<Party>(HttpMethod.Post, "/party/invites", new { uuid = _uuidHelper.RequireUuid(uuid) }, cancellationToken));
            }
        }

        public async Task Join(string partyId, CancellationToken cancellationToken)
        {
            await set(await _client.Send<Party>(HttpMethod.Post, $"/party/{_uuidHelper.RequireUuid(partyId)}/join", new { }, cancellationToken));
            await _social.SyncNow(cancellationToken);
        }

        public async Task Decline(string partyId, CancellationToken cancellationToken)
        {
            await _client.Send(HttpMethod.Delete, $"/party/invites/{_uuidHelper.RequireUuid(partyId)}", cancellationToken: cancellationToken);
            await _social.SyncNow(cancellationToken);
        }

        public async Task Leave(CancellationToken cancellationToken)
        {
            await _client.Send(HttpMethod.Delete, "/party", cancellationToken: cancellationToken);
            await set(null);
        }

        public async Task Kick(string uuid, CancellationToken cancellationToken) =>
            await set(await _client.Send<Party>(HttpMethod.Delete, $"/party/members/{_uuidHelper.RequireUuid(uuid)}", cancellationToken: cancellationToken));

        public async Task Move(string address, string? minecraft, CancellationToken cancellationToken)
        {
            if (!await _serverPing.IsValidAddress(address))
            {
                throw new AxoException("servers.addressInvalid");
            }

            await _client.Send(HttpMethod.Post, "/party/move", new { address = address.Trim(), minecraft = await _textHelper.Clean(minecraft ?? "", 64) }, cancellationToken);
            await _social.SyncNow(cancellationToken);
        }

        private Task set(Party? party)
        {
            Current = party;
            _events.Publish("party.changed", party);
            return Task.CompletedTask;
        }
    }
}
