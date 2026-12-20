using System.Diagnostics;
using System.IO.Pipes;

namespace AxoClient.Agent
{
    // Was man in der Konsole sieht: nur den Code. Die Arbeit macht der Teil im Hintergrund, den die Konsole bei Bedarf startet.
    public sealed class AgentConsole
    {
        private readonly AgentFolders _folders;

        public AgentConsole(AgentFolders folders)
        {
            _folders = folders;
        }

        public async Task<int> Pair()
        {
            await using var pipe = await connect(1000) ?? await startService();
            if (pipe == null)
            {
                await Console.Error.WriteLineAsync($"Das Programm konnte nicht starten. Mehr dazu steht in {Path.Combine(_folders.Data, "logs")}.");
                return 1;
            }

            using var reader = new StreamReader(pipe, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
            await writer.WriteLineAsync("pair");
            try
            {
                while (await reader.ReadLineAsync() is { } line)
                {
                    switch (line.Split(' ', 2))
                    {
                        case ["code", var code]:
                            await Console.Out.WriteLineAsync();
                            await Console.Out.WriteLineAsync($"  Code für AxoClient:  {code}");
                            break;
                        case ["offline"]:
                            await Console.Out.WriteLineAsync("  Keine Verbindung zum AxoClient-Dienst. Neuer Versuch läuft ...");
                            break;
                        case ["paired", var name]:
                            await Console.Out.WriteLineAsync();
                            await Console.Out.WriteLineAsync($"  Verbunden mit {name}. Du kannst die Konsole jetzt schließen.");
                            await Console.Out.WriteLineAsync();
                            return 0;
                    }
                }
            }
            catch (IOException)
            {
            }

            await Console.Error.WriteLineAsync("Das Programm wurde beendet.");
            return 1;
        }

        public async Task<int> Stop()
        {
            await using var pipe = await connect(1000);
            if (pipe == null)
            {
                await Console.Out.WriteLineAsync("Das Programm läuft nicht.");
                return 0;
            }

            await using var writer = new StreamWriter(pipe) { AutoFlush = true };
            await writer.WriteLineAsync("stop");
            await Console.Out.WriteLineAsync("Die Server werden gespeichert und gestoppt.");
            return 0;
        }

        private async Task<NamedPipeClientStream?> connect(int milliseconds)
        {
            var pipe = new NamedPipeClientStream(".", _folders.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.ConnectAsync(milliseconds);
                return pipe;
            }
            catch (Exception exception) when (exception is TimeoutException or IOException)
            {
                await pipe.DisposeAsync();
                return null;
            }
        }

        private async Task<NamedPipeClientStream?> startService()
        {
            // Mit eigenen Ein- und Ausgaben, damit im Hintergrund nichts an dieser Konsole hängt.
            using var service = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--service")
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = _folders.Data
            });
            for (var attempt = 0; attempt < 40 && service is { HasExited: false }; attempt++)
            {
                if (await connect(500) is { } pipe)
                {
                    return pipe;
                }
            }

            return null;
        }
    }
}
