namespace AxoClient.DataModel.Social
{
    /// <summary>Ein geschickter Screenshot: Dateiname, Bild als Base64 (JPEG oder PNG), Aufnahmezeit und Name der Instanz.</summary>
    public sealed record ScreenshotPayload(string File, string Image, DateTimeOffset TakenAt, string? Instance);
}
