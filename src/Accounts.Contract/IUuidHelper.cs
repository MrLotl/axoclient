namespace AxoClient.Accounts.Contract
{
    public interface IUuidHelper
    {
        string FormatUuid(string uuid);

        string RequireUuid(string uuid);
    }
}
