using System.Text.RegularExpressions;
using AxoClient.Launch.Contract;

namespace AxoClient.Launch
{
    public partial class VersionRange : IVersionRange
    {
        public bool Satisfies(string version, string? range, bool unknown = true)
        {
            if (string.IsNullOrWhiteSpace(range))
            {
                return true;
            }
            range = operatorSpace().Replace(range.Trim(), "$1");
            try
            {
                if (range[0] is '[' or '(')
                {
                    return mavenSatisfies(version, range);
                }

                return range.Split("||").Any(alternative => alternative.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .All(predicate => predicateSatisfies(version, predicate.Trim(), unknown)));
            }
            catch (FormatException)
            {
                return unknown;
            }
        }

        public Task<bool> SatisfiesLoosely(string version, string? range)
        {
            if (Satisfies(version, range))
            {
                return Task.FromResult(true);
            }

            int[] own;
            try
            {
                own = getParts(version);
            }
            catch (FormatException)
            {
                return Task.FromResult(true);
            }
            foreach (Match token in versionToken().Matches(range ?? ""))
            {
                try
                {
                    var tokenParts = getParts(token.Value);
                    if (tokenParts[0] == own[0] && tokenParts[1] == own[1])
                    {
                        return Task.FromResult(true);
                    }
                }
                catch (FormatException)
                {
                }
            }
            return Task.FromResult(false);
        }

        [GeneratedRegex(@"\d+\.\d+(?:\.\d+)?")]
        private partial Regex versionToken();

        private bool predicateSatisfies(string version, string predicate, bool unknown)
        {
            if (predicate is "*" or "" or "x" or "X")
            {
                return true;
            }

            var match = predicatePattern().Match(predicate);
            if (!match.Success)
            {
                return unknown;
            }

            var operation = match.Groups[1].Value;
            var target = match.Groups[2].Value;

            if (target.Contains('x') || target.Contains('X') || target.EndsWith(".*"))
            {
                var prefix = target.Split('.').TakeWhile(part => part is not ("x" or "X" or "*")).ToArray();
                var parts = getParts(version);
                return prefix.Select((prefixPart, index) => index < parts.Length && parts[index].ToString() == prefixPart).All(matches => matches);
            }

            var cmp = Compare(version, target);
            return operation switch
            {
                ">=" => cmp >= 0,
                ">" => cmp > 0,
                "<=" => cmp <= 0,
                "<" => cmp < 0,
                "=" or "" => cmp == 0 || (operation == "" && isPrefix(target, version)),
                "~" => cmp >= 0 && sameMinor(version, target),
                "^" => cmp >= 0 && getParts(version)[0] == getParts(target)[0],
                _ => unknown
            };
        }

        private bool isPrefix(string target, string version) =>
            version.StartsWith(target + ".", StringComparison.Ordinal) && getParts(target).Length < 3;

        private bool sameMinor(string firstVersion, string secondVersion)
        {
            var firstParts = getParts(firstVersion);
            var secondParts = getParts(secondVersion);
            return firstParts[0] == secondParts[0] && firstParts[1] == secondParts[1];
        }

        private bool mavenSatisfies(string version, string range)
        {
            foreach (var part in mavenParts().Matches(range).Select(match => match.Value))
            {
                var inclusiveLow = part[0] == '[';
                var inclusiveHigh = part[^1] == ']';
                var inner = part[1..^1].Split(',');
                if (inner.Length == 1)
                {
                    if (Compare(version, inner[0].Trim()) == 0)
                    {
                        return true;
                    }

                    continue;
                }
                var low = inner[0].Trim();
                var high = inner[1].Trim();
                var okLow = low.Length == 0 || (inclusiveLow ? Compare(version, low) >= 0 : Compare(version, low) > 0);
                var okHigh = high.Length == 0 || (inclusiveHigh ? Compare(version, high) <= 0 : Compare(version, high) < 0);
                if (okLow && okHigh)
                {
                    return true;
                }
            }
            return false;
        }

        public int Compare(string firstVersion, string secondVersion)
        {
            var firstParts = getParts(firstVersion);
            var secondParts = getParts(secondVersion);
            for (var index = 0; index < 3; index++)
            {
                if (firstParts[index] != secondParts[index])
                {
                    return firstParts[index].CompareTo(secondParts[index]);
                }
            }
            var preA = firstVersion.Split('+')[0].Contains('-');
            var preB = secondVersion.Split('+')[0].Contains('-');
            return preA == preB ? 0 : preA ? -1 : 1;
        }

        private int[] getParts(string version)
        {
            var core = version.Split('-', '+')[0];
            var parts = core.Split('.').Select(part => int.TryParse(new string(part.TakeWhile(char.IsDigit).ToArray()), out var parsed) ? parsed : 0)
                .ToList();
            if (parts.Count == 0)
            {
                throw new FormatException();
            }

            while (parts.Count < 3)
            {
                parts.Add(0);
            }

            return parts.ToArray();
        }

        [GeneratedRegex(@"^(>=|<=|>|<|=|~|\^)?\s*([0-9][0-9A-Za-z.\-+*]*)$")]
        private partial Regex predicatePattern();

        [GeneratedRegex(@"(>=|<=|>|<|=|~|\^)\s+")]
        private partial Regex operatorSpace();

        [GeneratedRegex(@"[\[\(][^\]\)]*[\]\)]")]
        private partial Regex mavenParts();
    }
}
