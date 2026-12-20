namespace AxoClient.DataModel.Content
{
    // Ein Ordner mit Einstellungsdateien: bearbeitet werden nur Dateien in den Unterordnern "Roots" und die einzelnen "RootFiles".
    public sealed record ConfigFolder(string Directory, string BackupDirectory, IReadOnlyList<string> Roots, IReadOnlyList<string> RootFiles);
}
