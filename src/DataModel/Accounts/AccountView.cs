namespace AxoClient.DataModel.Accounts
{
    public sealed record AccountView(string Uuid, string Name, AccountType Type, bool Active, string HeadUrl, bool NeedsLogin);
}
