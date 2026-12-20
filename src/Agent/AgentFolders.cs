namespace AxoClient.Agent
{
    // Wo das Programm seine eigenen Daten und wo es die Minecraft-Server ablegt.
    public sealed record AgentFolders(string Data, string Servers)
    {
        private const string ServerFolder = "Minecraft-Server";

        // Zum Testen neben einem laufenden Programm: eigener Ordner für alles.
        public static AgentFolders Default()
        {
            if (Environment.GetEnvironmentVariable("AXOSERVER_HOME") is { Length: > 0 } custom)
            {
                var root = Path.GetFullPath(custom);
                return new(Path.Combine(root, "data"), Path.Combine(root, ServerFolder));
            }

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsWindows())
            {
                return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxoServer"), Path.Combine(home, ServerFolder));
            }

            return Environment.IsPrivilegedProcess
                ? new("/var/lib/axoserver", "/" + ServerFolder)
                : new(Path.Combine(home, ".axoserver"), Path.Combine(home, ServerFolder));
        }

        // Nur der eigene Benutzer darf hinein: hier liegen die Schlüssel der gekoppelten AxoClients.
        public void Create()
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(Data);
            }
            else
            {
                Directory.CreateDirectory(Data, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        // Unter Linux ist das ein Socket in diesem Ordner, unter Windows ein Name für das ganze System.
        public string PipeName => OperatingSystem.IsWindows()
            ? "axoserver-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Data)))[..16]
            : Path.Combine(Data, "axoserver.sock");
    }
}
