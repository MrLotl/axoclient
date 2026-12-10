namespace AxoClient.DataModel.Launch
{
    public sealed record CrashSuspect(string File, string Name, bool CanRollback = false);
}
