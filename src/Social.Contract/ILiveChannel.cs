using System.Text.Json;
using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface ILiveChannel : IAsyncDisposable
    {
        event Action<RemoteEmote>? EmoteReceived;

        event Action<string, JsonElement>? WorldReceived;

        Task SetServer(string? address);

        Task SendEmote(string? emote, string? otherAnimation = null, string? animation = null);

        Task SendWorld(object? worldInfo);

        Task<JsonElement?> PeekWorld(string address, string host, TimeSpan wait, CancellationToken cancellationToken);
    }
}
