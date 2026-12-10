using System.Diagnostics;
using AxoClient.Updates.Contract;

namespace AxoClient.Updates
{
    public class InstallLocation : IInstallLocation
    {
        public string Directory { get; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "AxoClient");

        public string ExePath => Path.Combine(Directory, "AxoClient.exe");

        public string OldExePath => ExePath + ".old";

        public bool IsInstalled =>
            Environment.ProcessPath is { } exePath && string.Equals(Path.GetFullPath(exePath), ExePath, StringComparison.OrdinalIgnoreCase);

        public bool IsSingleFile => string.IsNullOrEmpty(typeof(InstallLocation).Assembly.Location);

        public async Task ReplaceExe(string newExePath, bool copy)
        {
            System.IO.Directory.CreateDirectory(Directory);
            await TryDeleteOld();
            if (File.Exists(ExePath))
            {
                File.Move(ExePath, OldExePath, overwrite: true);
            }

            try
            {
                if (copy)
                {
                    File.Copy(newExePath, ExePath, overwrite: true);
                }
                else
                {
                    File.Move(newExePath, ExePath, overwrite: true);
                }
            }
            catch
            {
                if (!File.Exists(ExePath) && File.Exists(OldExePath))
                {
                    File.Move(OldExePath, ExePath);
                }

                throw;
            }
        }

        public string PreviousExePath => Path.Combine(Directory, "AxoClient.previous.exe");

        public string? PreviousVersion
        {
            get
            {
                try
                {
                    return File.Exists(PreviousExePath) ? FileVersionInfo.GetVersionInfo(PreviousExePath).ProductVersion?.Split('+')[0] : null;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    return null;
                }
            }
        }

        public Task KeepOldAsPrevious()
        {
            try
            {
                if (File.Exists(OldExePath))
                {
                    File.Move(OldExePath, PreviousExePath, overwrite: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }

            return Task.CompletedTask;
        }

        public Task TryDeleteOld()
        {
            try
            {
                if (File.Exists(OldExePath))
                {
                    File.Delete(OldExePath);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }

            return Task.CompletedTask;
        }
    }
}
