namespace AxoClient.Common
{
    public class DirectoryHelper : IDirectoryHelper
    {
        public Task<long> Size(string directory)
        {
            try
            {
                if (!Directory.Exists(directory))
                {
                    return Task.FromResult<long>(0);
                }
                return Task.FromResult(new DirectoryInfo(directory).EnumerateFiles("*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true
                }).Sum(file => file.Length));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return Task.FromResult<long>(0);
            }
        }
    }
}
