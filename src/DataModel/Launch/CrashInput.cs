namespace AxoClient.DataModel.Launch
{
    public sealed record CrashInput(int ExitCode, string? CrashReport, string? HsErr, string LogTail, string? CrashReportFile);
}
