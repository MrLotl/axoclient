using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    public interface IEmoteLibrary
    {
        IReadOnlyList<(string Id, string Name)> BuiltIn { get; }

        Task<IReadOnlyList<EmoteView>> List(CancellationToken cancellationToken = default);

        Task<IReadOnlyList<string?>> Slots(CancellationToken cancellationToken = default);

        Task SetSlots(IReadOnlyList<string?> slots, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<EmoteView>> Import(string sourcePath, CancellationToken cancellationToken = default);

        Task Rename(string id, string name, CancellationToken cancellationToken = default);

        Task SetOptions(string id, bool loop, bool moving, CancellationToken cancellationToken = default);

        Task Remove(string id, CancellationToken cancellationToken = default);

        Task<string?> BuiltInAnimations();

        Task<(string Json, string? Animation)?> Animation(string id, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<(EmoteItem Item, string Json)>> AllWithAnimations(CancellationToken cancellationToken = default);
    }
}
