using System.Text.Json.Nodes;

namespace AxoClient.Accounts.Contract
{
    public interface ITokenStore
    {
        JsonNode? Get(string key);

        Task<string?> GetString(string key);

        void Set(string key, JsonNode? value);

        Task Remove(string key);

        Task RemoveWhere(Func<string, bool> predicate);
    }
}
