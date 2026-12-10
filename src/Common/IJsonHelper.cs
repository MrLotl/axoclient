using System.Text.Json;

namespace AxoClient.Common
{
    public interface IJsonHelper
    {
        JsonSerializerOptions Options { get; }

        JsonSerializerOptions Compact { get; }

        Task<string> Serialize<T>(T value, bool indented = true);

        Task<T?> Deserialize<T>(string json);
    }
}
