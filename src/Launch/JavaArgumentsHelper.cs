using System.Text;
using System.Text.RegularExpressions;
using AxoClient.Launch.Contract;

namespace AxoClient.Launch
{
    public partial class JavaArgumentsHelper : IJavaArgumentsHelper
    {
        public Task<bool> HasMemoryArgument(string arguments)
        {
            return Task.FromResult(memoryArgumentPattern().IsMatch(arguments));
        }

        public async Task<string> StripMemory(string arguments)
        {
            return string.Join(' ', (await Split(arguments)).Where(argument => !memoryArgumentPattern().IsMatch(argument)));
        }

        public async Task<bool> IsValid(string arguments)
        {
            if (arguments.Count(character => character == '"') % 2 != 0 || arguments.Any(char.IsControl))
            {
                return false;
            }
            var parts = await Split(arguments);
            return parts.Count > 0 && parts.All(part => part.StartsWith('-') && part.Length > 1)
                                   && !parts.Any(part => part.StartsWith("-jar", StringComparison.Ordinal) || part is "-cp" or "-classpath");
        }

        public Task<List<string>> Split(string arguments)
        {
            var result = new List<string>();
            var current = new StringBuilder();
            var quoted = false;
            foreach (var character in arguments)
            {
                if (character == '"')
                {
                    quoted = !quoted;
                }
                else if (char.IsWhiteSpace(character) && !quoted)
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                        current.Clear();
                    }
                }
                else
                {
                    current.Append(character);
                }
            }
            if (current.Length > 0)
            {
                result.Add(current.ToString());
            }
            return Task.FromResult(result);
        }

        [GeneratedRegex(@"(^|\s)-Xm[xs]\d+[kKmMgG]?\b")]
        private partial Regex memoryArgumentPattern();
    }
}
