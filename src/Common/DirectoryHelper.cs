namespace AxoClient.Common
{
    public class DirectoryHelper : IDirectoryHelper
    {
        public long Size(string directory)
        {
            try
            {
                if (!Directory.Exists(directory))
                {
                    return 0;
                }
                return new DirectoryInfo(directory).EnumerateFiles("*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true
                }).Sum(file => file.Length);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }
}
