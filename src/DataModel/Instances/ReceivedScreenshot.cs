namespace AxoClient.DataModel.Instances
{
    public sealed record ReceivedScreenshot(string FromUuid, string FromName, DateTimeOffset TakenAt, string? InstanceName);
}
