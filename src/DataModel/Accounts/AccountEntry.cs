namespace AxoClient.DataModel.Accounts
{
    public sealed class AccountEntry
    {
        public string Uuid { get; set; } = "";
        public string Name { get; set; } = "";
        public AccountType Type { get; set; } = AccountType.Microsoft;

        public string? Skin { get; set; }
        public AccountCapes Capes { get; set; } = new();
        public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
