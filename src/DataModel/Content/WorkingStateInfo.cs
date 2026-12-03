namespace AxoClient.DataModel.Content
{
    /// <summary>Wie weit die Instanz vom letzten funktionierenden Stand entfernt ist.</summary>
    public sealed record WorkingStateInfo(
        DateTimeOffset SavedAt,
        bool Differs,
        IReadOnlyList<string> Added,
        IReadOnlyList<string> Removed,
        IReadOnlyList<string> Changed,

        /// <summary>Es gibt einen Stand von vor dem letzten Wiederherstellen, der zurückgeholt werden kann.</summary>
        DateTimeOffset? UndoSavedAt);
}
