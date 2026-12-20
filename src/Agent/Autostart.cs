using System.Diagnostics;
using AxoClient.Common;

namespace AxoClient.Agent
{
    // Startet das Programm nach einem Neustart des Rechners von selbst. Geht mit systemd und Root-Rechten.
    public sealed class Autostart
    {
        private const string Unit = "/etc/systemd/system/axoserver.service";
        private readonly string _program;

        public Autostart(AppPaths paths)
        {
            _program = Path.Combine(paths.Root, "axoserver");
        }

        // null: wird hier nicht unterstützt
        public bool? Enabled => OperatingSystem.IsLinux() && Environment.IsPrivilegedProcess && Directory.Exists("/run/systemd/system") ? File.Exists(Unit) : null;

        public async Task Set(bool enabled)
        {
            if (Enabled == null || Environment.ProcessPath is not { } current)
            {
                throw new AxoException("remote.autostartUnavailable");
            }

            if (!enabled)
            {
                await systemctl("disable", "axoserver.service");
                File.Delete(Unit);
                await systemctl("daemon-reload");
                return;
            }

            // Die heruntergeladene Datei könnte verschoben werden, deshalb startet systemd eine eigene Kopie.
            if (current != _program)
            {
                var copy = _program + ".new";
                File.Copy(current, copy, overwrite: true);
                File.Move(copy, _program, overwrite: true);
            }

            // Beim Herunterfahren bekommt nur das Programm Bescheid und stoppt dann seine Server geordnet.
            await File.WriteAllTextAsync(Unit, $"""
                [Unit]
                Description=AxoClient Server-Programm
                After=network-online.target
                Wants=network-online.target

                [Service]
                ExecStart={_program} --service
                Restart=on-failure
                RestartSec=5
                KillMode=mixed
                TimeoutStopSec=120

                [Install]
                WantedBy=multi-user.target

                """.ReplaceLineEndings("\n"));
            await systemctl("daemon-reload");
            await systemctl("enable", "axoserver.service");
        }

        private static async Task systemctl(params string[] arguments)
        {
            using var process = Process.Start(new ProcessStartInfo("systemctl", arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var error = process.StandardError.ReadToEndAsync();
            await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
            {
                throw new IOException((await error).Trim());
            }
        }
    }
}
