namespace AxoClient.Updates.Contract
{
    public interface IInstallLocation
    {
        string Directory { get; }

        string ExePath { get; }

        string OldExePath { get; }

        bool IsInstalled { get; }

        bool IsSingleFile { get; }

        Task ReplaceExe(string newExePath, bool copy);

        Task TryDeleteOld();

        string PreviousExePath { get; }

        string? PreviousVersion { get; }

        Task KeepOldAsPrevious();
    }
}
