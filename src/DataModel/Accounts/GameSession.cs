using System.Text.Json.Serialization;

namespace AxoClient.DataModel.Accounts
{
    public sealed record GameSession(string Uuid, string Name, string AccessToken, string? Xuid, AccountType Type)
    {
        [JsonIgnore]
        public string CompactUuid => Uuid.Replace("-", "").ToLowerInvariant();
    }
}
