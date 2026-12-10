namespace AxoClient.Social.Contract
{
    public interface IOptionsFile
    {
        Task<string> Filter(string text);
    }
}
