using AxoClient.Common;

namespace AxoClient.DataModel.Accounts
{
    public sealed class AccountsDocument : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public string? Active { get; set; }
        public List<AccountEntry> Accounts { get; set; } = [];
    }
}
