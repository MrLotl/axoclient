using System.Globalization;
using System.Text.RegularExpressions;
using AxoClient.DataModel.Servers;

namespace AxoClient.Servers
{
    // Paper nennt seine TPS selbst. Alle anderen werden nach ihrer Spielzeit in Ticks gefragt, zwei Antworten ergeben die TPS dazwischen.
    public sealed partial class TpsProbe
    {
        private const int MaxFailures = 3;
        private static readonly TimeSpan _answerTime = TimeSpan.FromSeconds(5);

        private readonly bool _paper;
        private readonly bool _supported;
        private readonly Func<DateTimeOffset> _now;
        private readonly Lock _lock = new();
        private DateTimeOffset? _asked;
        private (DateTimeOffset At, long Ticks)? _previous;
        private int _failures;
        private int _lag;

        public TpsProbe(ServerSoftware software, Func<DateTimeOffset>? now = null)
        {
            _paper = software == ServerSoftware.Paper;
            _supported = software != ServerSoftware.Velocity;
            _now = now ?? (() => DateTimeOffset.Now);
        }

        public double? Tps { get; private set; }

        // Der nächste Konsolenbefehl oder null, wenn der Server auf diese Frage nicht antwortet.
        public string? Ask()
        {
            lock (_lock)
            {
                if (_asked != null)
                {
                    _failures++;
                    _asked = null;
                    Tps = null;
                }

                if (!_supported || _failures >= MaxFailures)
                {
                    return null;
                }

                _asked = _now();
                return _paper ? "tps" : "time query gametime";
            }
        }

        public void Reset()
        {
            lock (_lock)
            {
                Tps = null;
                _previous = null;
                _asked = null;
            }
        }

        // Liefert true für die Antwort auf die eigene Abfrage, aber nicht für eine, die der Nutzer selbst gestellt hat.
        public bool Answers(string line)
        {
            lock (_lock)
            {
                if (_asked is not { } asked || _now() - asked > _answerTime)
                {
                    return false;
                }

                var plain = formatting().Replace(line, "");
                var match = _paper ? paperTps().Match(plain) : gameTime().Match(plain);
                if (!match.Success)
                {
                    return false;
                }

                _asked = null;
                _failures = 0;
                if (_paper)
                {
                    Tps = limit(double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
                    return true;
                }

                var current = (At: _now(), Ticks: long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
                if (_previous is { } previous && (current.At - previous.At).TotalSeconds > 1)
                {
                    Tps = limit((current.Ticks - previous.Ticks) / (current.At - previous.At).TotalSeconds);
                }
                _previous = current;
                return true;
            }
        }

        // Merkt sich, wie weit der Server laut eigener Warnung zurücklag.
        public void Notice(string line)
        {
            if (overloaded().Match(line) is { Success: true } match && int.TryParse(match.Groups[1].Value, out var behind))
            {
                lock (_lock)
                {
                    _lag += behind;
                }
            }
        }

        public int? TakeLag()
        {
            lock (_lock)
            {
                var lag = _lag;
                _lag = 0;
                return lag > 0 ? lag : null;
            }
        }

        private static double limit(double tps) => Math.Round(Math.Clamp(tps, 0, 20), 1);

        [GeneratedRegex(@"TPS from last [^:]*: \*?(\d+(?:\.\d+)?)")]
        private static partial Regex paperTps();

        [GeneratedRegex(@"\btime is (\d+)")]
        private static partial Regex gameTime();

        [GeneratedRegex(@"Can't keep up!.*?Running (\d+)ms")]
        private static partial Regex overloaded();

        [GeneratedRegex("\u001b\\[[0-9;]*m|§.")]
        private static partial Regex formatting();
    }
}
