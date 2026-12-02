using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>Vorschau auf Pakete und geteilte Instanzen, bevor man sie annimmt.</summary>
    public interface IRecipePreviews
    {
        /// <summary>Vorschau auf ein Paket aus dem Postfach.</summary>
        Task<RecipePreview> Inbox(string id, CancellationToken cancellationToken);

        /// <summary>Vorschau auf die aktuelle Fassung einer geteilten Instanz.</summary>
        Task<RecipePreview> Pack(string packId, CancellationToken cancellationToken);
    }
}
