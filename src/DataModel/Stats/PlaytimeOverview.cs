namespace AxoClient.DataModel.Stats
{
    public sealed record PlaytimeOverview(
        long TotalSeconds,
        long Last7DaysSeconds,
        long Last30DaysSeconds,
        int ActiveDays,
        int CurrentStreak,
        int LongestStreak,
        string? FirstPlayed,

        IReadOnlyDictionary<string, long> Days,

        IReadOnlyList<long> Weekdays,
        IReadOnlyList<InstancePlaytime> Instances,
        IReadOnlyList<PlacePlaytime> Places,
        YearReview Year);
}
