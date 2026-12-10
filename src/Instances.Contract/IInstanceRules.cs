namespace AxoClient.Instances.Contract
{
    public interface IInstanceRules
    {
        Task<string> CleanName(string? name);
    }
}
