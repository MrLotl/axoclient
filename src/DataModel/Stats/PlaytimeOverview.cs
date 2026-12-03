namespace AxoClient.DataModel.Stats
{
    /// <summary>Spielzeit über alle Instanzen für die Seite "Statistik".</summary>
    public sealed record PlaytimeOverview(
        long TotalSeconds,
        long Last7DaysSeconds,
        long Last30DaysSeconds,
        int ActiveDays,
        int CurrentStreak,
        int LongestStreak,
        string? FirstPlayed,

        /// <summary>Sekunden je Tag (<c>yyyy-MM-dd</c>, Ortszeit), höchstens ein gutes Jahr zurück.</summary>
        IReadOnlyDictionary<string, long> Days,

        /// <summary>Sekunden je Wochentag, Montag zuerst.</summary>
        IReadOnlyList<long> Weekdays,
        IReadOnlyList<InstancePlaytime> Instances,
        IReadOnlyList<PlacePlaytime> Places,
        YearReview Year);
}
