using Microsoft.VisualBasic.FileIO;

namespace AxoClient.Common
{
    // Unter Windows in den Papierkorb. Ein Server unter Linux hat keinen, dort wird endgültig gelöscht.
    public static class Recycle
    {
        public static void File(string path)
        {
            if (OperatingSystem.IsWindows())
            {
                FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
            else
            {
                System.IO.File.Delete(path);
            }
        }

        public static void Directory(string path)
        {
            if (OperatingSystem.IsWindows())
            {
                FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
            else
            {
                System.IO.Directory.Delete(path, recursive: true);
            }
        }
    }
}
