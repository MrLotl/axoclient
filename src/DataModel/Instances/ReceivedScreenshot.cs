namespace AxoClient.DataModel.Instances
{
    /// <summary>Begleitdatei eines geschickten Screenshots: wer ihn geschickt hat und aus welcher Instanz er stammt.</summary>
    public sealed record ReceivedScreenshot(string FromUuid, string FromName, DateTimeOffset TakenAt, string? InstanceName);
}
