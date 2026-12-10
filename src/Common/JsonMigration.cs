using System.Text.Json.Nodes;

namespace AxoClient.Common
{
    public sealed record JsonMigration(int From, Action<JsonObject> Apply);
}
