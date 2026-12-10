using System.Diagnostics;
using System.Runtime.InteropServices;
using AxoClient.App.Shell;
using AxoClient.Common;
using AxoClient.Updates.Contract;
using Microsoft.Win32;

namespace AxoClient.App
{
    public class Installer
    {
        private readonly IAppLog _appLog;
        private readonly IAppInfo _appInfo;
        private readonly IInstallLocation _installLocation;
        private readonly NativeMessage _nativeMessage;
        private readonly ShortcutFactory _shortcuts;
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AxoClient";
        private readonly string _name = $"AxoClient-{Environment.UserName}-{Environment.UserDomainName}".Replace('\\', '_');

        public Installer(IAppLog appLog, IAppInfo appInfo, IInstallLocation installLocation, NativeMessage nativeMessage, ShortcutFactory shortcuts)
        {
            _shortcuts = shortcuts;
            _appLog = appLog;
            _appInfo = appInfo;
            _installLocation = installLocation;
            _nativeMessage = nativeMessage;
        }

        public async Task<int?> Handle(string[] arguments)
        {
            try
            {
                if (arguments.Contains("--uninstall"))
                {
                    return await uninstall();
                }
                if (_installLocation.IsSingleFile && !_installLocation.IsInstalled)
                {
                    return await install();
                }
                await waitForPreviousVersion(arguments);
                if (_installLocation.IsInstalled)
                {
                    await _installLocation.KeepOldAsPrevious();
                    await registerUninstall();
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or COMException)
            {
                _appLog.Warn("Installation", exception);
                if (arguments.Contains("--uninstall") || (_installLocation.IsSingleFile && !_installLocation.IsInstalled))
                {
                    await _nativeMessage.Show("AxoClient konnte nicht installiert werden", exception.Message);
                    return 1;
                }
            }
            return null;
        }

        private async Task<int> install()
        {
            while (await launcherRunning())
            {
                if (!await _nativeMessage.RetryCancel("AxoClient-Setup",
                        "AxoClient läuft noch. Schließe AxoClient (auch unten rechts im Infobereich) und klicke auf „Wiederholen“."))
                {
                    return 1;
                }
            }

            await _installLocation.ReplaceExe(Environment.ProcessPath!, copy: true);
            var exePath = _installLocation.ExePath;
            await _shortcuts.Create(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "AxoClient.lnk"), exePath);
            await _shortcuts.Create(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "AxoClient.lnk"), exePath);
            await registerUninstall();
            await removeOldVelopackInstall();
            Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = false, WorkingDirectory = _installLocation.Directory });
            return 0;
        }

        private async Task<int> uninstall()
        {
            if (await launcherRunning())
            {
                await _nativeMessage.Show("AxoClient deinstallieren", "AxoClient läuft noch. Bitte zuerst schließen.");
                return 1;
            }
            if (!await _nativeMessage.YesNo("AxoClient deinstallieren",
                    "AxoClient wirklich entfernen?\n\nDeine Instanzen, Welten und Einstellungen bleiben in %AppData%\\AxoClient erhalten."))
            {
                return 0;
            }

            await tryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "AxoClient.lnk"));
            await tryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "AxoClient.lnk"));
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
            using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true))
            {
                run?.DeleteValue("AxoClient", throwOnMissingValue: false);
            }

            Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{_installLocation.Directory}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetTempPath()
            });
            return 0;
        }

        private Task waitForPreviousVersion(string[] arguments)
        {
            var afterIndex = Array.IndexOf(arguments, "--after");
            if (afterIndex < 0 || afterIndex + 1 >= arguments.Length || !int.TryParse(arguments[afterIndex + 1], out var processId))
            {
                return Task.CompletedTask;
            }

            try
            {
                using var previous = Process.GetProcessById(processId);
                previous.WaitForExit(TimeSpan.FromSeconds(30));
            }
            catch (ArgumentException)
            {
            }

            return Task.CompletedTask;
        }

        private Task<bool> launcherRunning()
        {
            if (!Mutex.TryOpenExisting($"Local\\{_name}", out var mutex))
            {
                return Task.FromResult(false);
            }

            mutex.Dispose();
            return Task.FromResult(true);
        }

        private Task registerUninstall()
        {
            var exePath = _installLocation.ExePath;
            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
            if (key.GetValue("DisplayVersion") as string == _appInfo.Version && key.GetValue("InstallLocation") as string == _installLocation.Directory)
            {
                return Task.CompletedTask;
            }

            key.SetValue("DisplayName", "AxoClient");
            key.SetValue("DisplayVersion", _appInfo.Version);
            key.SetValue("Publisher", "AxoClient");
            key.SetValue("DisplayIcon", $"\"{exePath}\",0");
            key.SetValue("InstallLocation", _installLocation.Directory);
            key.SetValue("UninstallString", $"\"{exePath}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{exePath}\" --uninstall");
            key.SetValue("URLInfoAbout", AppInfo.Repository);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            if (File.Exists(exePath))
            {
                key.SetValue("EstimatedSize", (int)(new FileInfo(exePath).Length / 1024), RegistryValueKind.DWord);
            }

            return Task.CompletedTask;
        }

        private Task removeOldVelopackInstall()
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxoClient");
            if (!Directory.Exists(directory))
            {
                return Task.CompletedTask;
            }

            if (!File.Exists(Path.Combine(directory, "Update.exe")) && !Directory.Exists(Path.Combine(directory, "current"))
                                                               && !Directory.Exists(Path.Combine(directory, "packages")))
            {
                return Task.CompletedTask;
            }

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _appLog.Warn("Alte Velopack-Installation entfernen", exception);
            }

            return Task.CompletedTask;
        }

        private Task tryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _appLog.Warn($"{path} löschen", exception);
            }

            return Task.CompletedTask;
        }
    }
}
