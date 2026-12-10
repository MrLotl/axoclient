namespace AxoClient.Updates.Contract
{
    public interface IInstallLocation
    {
        string Directory { get; }

        string ExePath { get; }

        string OldExePath { get; }

        bool IsInstalled { get; }

        bool IsSingleFile { get; }

        void ReplaceExe(string newExePath, bool copy);

        void TryDeleteOld();

        string PreviousExePath { get; }

        string? PreviousVersion { get; }

        void KeepOldAsPrevious();
    }
}
