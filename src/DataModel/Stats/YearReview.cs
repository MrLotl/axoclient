namespace AxoClient.DataModel.Stats
{
    public sealed record YearReview(
        int Year,
        long Seconds,
        int ActiveDays,
        string? TopInstanceId,
        string? TopInstanceName,
        long TopInstanceSeconds,

        int TopMonth,
        long TopMonthSeconds,
        string? BestDay,
        long BestDaySeconds);
}
