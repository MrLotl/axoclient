using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IPartyManager
    {
        /// <summary>Eigene Gruppe, oder <c>null</c>.</summary>
        Party? Current { get; }

        /// <summary>Lädt Freunde ein; gibt es noch keine Gruppe, entsteht sie dabei.</summary>
        Task Invite(IReadOnlyCollection<string> uuids, CancellationToken cancellationToken);

        Task Join(string partyId, CancellationToken cancellationToken);

        Task Decline(string partyId, CancellationToken cancellationToken);

        Task Leave(CancellationToken cancellationToken);

        Task Kick(string uuid, CancellationToken cancellationToken);

        /// <summary>Als Anführer: alle auf einen Server holen.</summary>
        Task Move(string address, string? minecraft, CancellationToken cancellationToken);
    }
}
