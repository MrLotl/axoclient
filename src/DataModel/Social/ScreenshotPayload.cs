namespace AxoClient.DataModel.Social
{
    public sealed record ScreenshotPayload(string File, string Image, DateTimeOffset TakenAt, string? Instance);
}
