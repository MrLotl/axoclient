namespace AxoClient.DataModel.Stats
{
    /// <summary>Jahresrückblick: das laufende Jahr in wenigen Zahlen.</summary>
    public sealed record YearReview(
        int Year,
        long Seconds,
        int ActiveDays,
        string? TopInstanceId,
        string? TopInstanceName,
        long TopInstanceSeconds,

        /// <summary>Monat mit der meisten Spielzeit (1–12), 0 ohne Spielzeit.</summary>
        int TopMonth,
        long TopMonthSeconds,
        string? BestDay,
        long BestDaySeconds);
}
