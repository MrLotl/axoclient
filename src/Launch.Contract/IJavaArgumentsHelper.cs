namespace AxoClient.Launch.Contract
{
    public interface IJavaArgumentsHelper
    {
        Task<bool> HasMemoryArgument(string arguments);

        Task<string> StripMemory(string arguments);

        Task<bool> IsValid(string arguments);

        Task<List<string>> Split(string arguments);
    }
}
