namespace AxoClient.Accounts.Contract
{
    public interface IDevAuthProvider : IAuthProvider
    {
        bool Enabled { get; }

        string PendingName { get; set; }

        string OfflineUuid(string name);
    }
}
