namespace AxoClient.Accounts.Contract
{
    public interface IUuidHelper
    {
        Task<string> FormatUuid(string uuid);

        string RequireUuid(string uuid);
    }
}
