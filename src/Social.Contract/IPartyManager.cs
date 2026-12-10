using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IPartyManager
    {
        Party? Current { get; }

        Task Invite(IReadOnlyCollection<string> uuids, CancellationToken cancellationToken);

        Task Join(string partyId, CancellationToken cancellationToken);

        Task Decline(string partyId, CancellationToken cancellationToken);

        Task Leave(CancellationToken cancellationToken);

        Task Kick(string uuid, CancellationToken cancellationToken);

        Task Move(string address, string? minecraft, CancellationToken cancellationToken);
    }
}
