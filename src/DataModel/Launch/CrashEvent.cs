namespace AxoClient.DataModel.Launch
{
    public sealed record CrashEvent(string InstanceId, string InstanceName, CrashAnalysis Analysis);
}
