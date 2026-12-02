namespace AxoClient.DataModel.Instances
{
    /// <summary>Ein Screenshot. <c>FromUuid</c>/<c>FromName</c>: von einem Freund geschickt (dann ist <c>InstanceId</c> "friends").</summary>
    public sealed record ScreenshotInfo(string File, DateTimeOffset TakenAt, long SizeBytes, string Url, int? Width, int? Height,
        string InstanceId = "", string InstanceName = "", string? FromUuid = null, string? FromName = null);
}
