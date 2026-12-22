namespace AxoClient.Common
{
    public static class AtomicFile
    {
        public static async Task WriteText(string path, string text, CancellationToken cancellationToken = default)
        {
            var temporary = path + ".tmp";
            await File.WriteAllTextAsync(temporary, text, cancellationToken);
            File.Move(temporary, path, overwrite: true);
        }
    }
}
