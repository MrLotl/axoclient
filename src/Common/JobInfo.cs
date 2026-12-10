namespace AxoClient.Common
{
    public sealed record JobInfo(
        string Id,
        string Kind,
        TextRef Title,
        JobState State,
        double? Progress,
        TextRef? Status,
        TextRef? Error,
        string? Subject);
}
