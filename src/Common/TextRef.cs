using System.Text.Json.Serialization;

namespace AxoClient.Common
{
    [method: JsonConstructor]
    public sealed record TextRef(string Code, Dictionary<string, object?>? Params = null)
    {
        public TextRef(string code, params (string Key, object? Value)[] arguments)
            : this(code, arguments.Length == 0 ? null : arguments.ToDictionary(argument => argument.Key, argument => argument.Value))
        {
        }

        public override string ToString()
        {
            if (Params is { Count: > 0 })
            {
                return $"{Code} {string.Join(", ", Params.Select(parameter => $"{parameter.Key}={parameter.Value}"))}";
            }
            return Code;
        }
    }
}
