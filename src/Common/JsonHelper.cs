using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AxoClient.Common
{
    public class JsonHelper : IJsonHelper
    {
        public JsonHelper()
        {
            Options = create(indented: true);
            Compact = create(indented: false);
        }

        public JsonSerializerOptions Options { get; }

        public JsonSerializerOptions Compact { get; }

        private JsonSerializerOptions create(bool indented)
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                WriteIndented = indented,
                DefaultIgnoreCondition = JsonIgnoreCondition.Never,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
                NumberHandling = JsonNumberHandling.Strict
            };
            options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
            return options;
        }

        public Task<string> Serialize<T>(T value, bool indented = true) =>
            Task.FromResult(JsonSerializer.Serialize(value, indented ? Options : Compact));

        public Task<T?> Deserialize<T>(string json) => Task.FromResult(JsonSerializer.Deserialize<T>(json, Options));
    }
}
