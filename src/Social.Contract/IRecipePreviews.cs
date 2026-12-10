using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IRecipePreviews
    {
        Task<RecipePreview> Inbox(string id, CancellationToken cancellationToken);

        Task<RecipePreview> Pack(string packId, CancellationToken cancellationToken);
    }
}
