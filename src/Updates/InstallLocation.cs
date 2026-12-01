using System.Diagnostics;
using AxoClient.Updates.Contract;

namespace AxoClient.Updates
{
    /// <summary>
    /// Wo der Launcher installiert ist: eine einzige <c>AxoClient.exe</c> in <c>%LocalAppData%\Programs\AxoClient</c>
    /// (keine Admin-Rechte nötig). Die Daten liegen getrennt davon in <c>%AppData%\AxoClient</c>.
    /// </summary>
    public class InstallLocation : IInstallLocation
    {
        public string Directory { get; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "AxoClient");

        public string ExePath => Path.Combine(Directory, "AxoClient.exe");

        /// <summary>Hier landet die laufende EXE beim Austausch; Windows erlaubt das Umbenennen einer laufenden Datei.</summary>
        public string OldExePath => ExePath + ".old";

        /// <summary>Läuft gerade die installierte EXE (und nicht z. B. ein Entwickler-Build)?</summary>
        public bool IsInstalled =>
            Environment.ProcessPath is { } exePath && string.Equals(Path.GetFullPath(exePath), ExePath, StringComparison.OrdinalIgnoreCase);

        /// <summary>Als Einzeldatei veröffentlicht (nur Release-Builds); Entwickler-Builds installieren sich nie selbst.</summary>
        public bool IsSingleFile => string.IsNullOrEmpty(typeof(InstallLocation).Assembly.Location);

        /// <summary>Neue EXE an ihren Platz: die alte (auch laufende) wird zu <c>.old</c> umbenannt.</summary>
        public void ReplaceExe(string newExePath, bool copy)
        {
            System.IO.Directory.CreateDirectory(Directory);
            TryDeleteOld();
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
                // Zurück zum alten Stand, damit nie gar keine EXE da ist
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

        public void KeepOldAsPrevious()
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
                // Läuft noch (gerade ausgetauscht); beim nächsten Start
            }
        }

        public void TryDeleteOld()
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
                // Läuft noch (gerade ausgetauscht); beim nächsten Start
            }
        }
    }
}
