using AxoClient.DataModel.Accounts;
using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IAxoCapeManager
    {
        Task<IReadOnlyList<OfficialCape>> Official(CancellationToken cancellationToken);

        Task<byte[]?> OfficialImage(string id, CancellationToken cancellationToken);

        Task<byte[]?> SubmissionImage(string id, CancellationToken cancellationToken);

        Task SetActive(AxoCapeChoice? choice, CancellationToken cancellationToken);

        event Action<string, string?>? ActiveChanged;

        Task Submit(string capeId, CancellationToken cancellationToken);

        Task Withdraw(string capeId, CancellationToken cancellationToken);

        Task Remove(string capeId, CancellationToken cancellationToken);

        Task ApplyReview(string localId, bool approved, string? reason, CancellationToken cancellationToken);

        Task<IReadOnlyList<CapeSubmission>> Submissions(CancellationToken cancellationToken);

        Task Review(string submissionId, bool approve, string? reason, CancellationToken cancellationToken);

        Task UploadOfficial(string name, byte[] png, CancellationToken cancellationToken);

        Task DeleteOfficial(string id, CancellationToken cancellationToken);

        Task<IReadOnlyList<AdminEntry>> Admins(CancellationToken cancellationToken);

        Task SetAdmin(string uuid, bool admin, CancellationToken cancellationToken);
    }
}
