namespace AxoClient.Launch.Contract
{
    public interface IJavaArgumentsHelper
    {
        bool HasMemoryArgument(string arguments);

        string StripMemory(string arguments);

        bool IsValid(string arguments);

        List<string> Split(string arguments);
    }
}
