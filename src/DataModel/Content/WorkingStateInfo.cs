namespace AxoClient.DataModel.Content
{
    public sealed record WorkingStateInfo(
        DateTimeOffset SavedAt,
        bool Differs,
        IReadOnlyList<string> Added,
        IReadOnlyList<string> Removed,
        IReadOnlyList<string> Changed,

        DateTimeOffset? UndoSavedAt);
}
