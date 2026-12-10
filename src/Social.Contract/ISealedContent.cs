using System.Text.Json;
using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface ISealedContent
    {
        Task<SealResult> Seal(string channel, string text, IReadOnlyCollection<string> uuids, CancellationToken cancellationToken);

        Task<OpenedContent> Open(JsonElement envelope, string channel, string sender, CancellationToken cancellationToken);
    }
}
