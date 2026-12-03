using System.Globalization;
using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Stats;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
    /// <summary>
    /// Fasst <c>playtime.json</c> und <c>places.json</c> aller Instanzen für die Seite "Statistik" zusammen. Ein Tag zählt
    /// als gespielt ab einer Minute Spielzeit.
    /// </summary>
    public sealed class PlaytimeStats : IPlaytimeStats
    {
        private const string DayFormat = "yyyy-MM-dd";
        private const long ActiveDaySeconds = 60;
        private const int MaxPlaces = 12;

        private readonly AppPaths _paths;
        private readonly IInstanceManager _instances;
        private readonly IPlaceTracker _places;
        private readonly IWorldManager _worlds;
        private readonly IServerListManager _serverLists;
        private readonly IJsonStoreFactory _jsonStoreFactory;

        public PlaytimeStats(AppPaths paths, IInstanceManager instances, IPlaceTracker places, IWorldManager worlds, IServerListManager serverLists,
            IJsonStoreFactory jsonStoreFactory)
        {
            _paths = paths;
            _instances = instances;
            _places = places;
            _worlds = worlds;
            _serverLists = serverLists;
            _jsonStoreFactory = jsonStoreFactory;
        }

        public async Task<PlaytimeOverview> Overview(CancellationToken cancellationToken = default)
        {
            var logs = new List<(Instance Instance, ActivityLog Log)>();
            var places = new List<PlacePlaytime>();
            foreach (var instance in await _instances.LoadAll(cancellationToken))
            {
                var log = await _jsonStoreFactory.Create<ActivityLog>(_paths.Fs, _paths.PlaytimeJson(instance.Id)).Load(cancellationToken);
                logs.Add((instance, log));
                places.AddRange(await placesOf(instance, cancellationToken));
            }

            var topPlaces = places.OrderByDescending(place => place.Seconds).Take(MaxPlaces).ToList();
            return Summarize(logs, topPlaces, DateTime.Today);
        }

        /// <summary>Rechnet die Übersicht aus den geladenen Daten; <paramref name="today"/> ist der heutige Tag (Ortszeit).</summary>
        internal PlaytimeOverview Summarize(IReadOnlyList<(Instance Instance, ActivityLog Log)> logs, IReadOnlyList<PlacePlaytime> places, DateTime today)
        {
            var days = new SortedDictionary<string, long>(StringComparer.Ordinal);
            foreach (var (_, log) in logs)
            {
                foreach (var (day, seconds) in log.Days)
                {
                    days[day] = days.GetValueOrDefault(day) + seconds;
                }
            }

            var weekdays = new long[7];
            foreach (var (day, seconds) in days)
            {
                if (tryParseDay(day, out var date))
                {
                    // Montag zuerst
                    weekdays[((int)date.DayOfWeek + 6) % 7] += seconds;
                }
            }

            var (current, longest) = streaks(days, today);
            var instances = logs
                .Select(entry => new InstancePlaytime(entry.Instance.Id, entry.Instance.Name, entry.Log.TotalSeconds,
                    sumSince(entry.Log.Days, today.AddDays(-29)), sumYear(entry.Log.Days, today.Year), entry.Log.LastPlayed))
                .Where(instancePlaytime => instancePlaytime.TotalSeconds > 0)
                .OrderByDescending(instancePlaytime => instancePlaytime.TotalSeconds)
                .ToList();
            var firstPlayed = logs.Select(entry => entry.Log.FirstPlayed).Where(day => day != null).Order(StringComparer.Ordinal).FirstOrDefault();
            return new PlaytimeOverview(
                logs.Sum(entry => entry.Log.TotalSeconds),
                sumSince(days, today.AddDays(-6)),
                sumSince(days, today.AddDays(-29)),
                days.Count(day => day.Value >= ActiveDaySeconds),
                current,
                longest,
                firstPlayed,
                days,
                weekdays,
                instances,
                places,
                yearReview(days, instances, today.Year));
        }

        private YearReview yearReview(IReadOnlyDictionary<string, long> days, IReadOnlyList<InstancePlaytime> instances, int year)
        {
            var prefix = year.ToString(CultureInfo.InvariantCulture) + "-";
            var inYear = days.Where(day => day.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            var months = new long[12];
            foreach (var (day, seconds) in inYear)
            {
                if (tryParseDay(day, out var date))
                {
                    months[date.Month - 1] += seconds;
                }
            }

            var topMonthSeconds = months.Max();
            var topMonth = topMonthSeconds > 0 ? Array.IndexOf(months, topMonthSeconds) + 1 : 0;
            var bestDay = inYear.OrderByDescending(day => day.Value).FirstOrDefault();
            var topInstance = instances.Where(instancePlaytime => instancePlaytime.YearSeconds > 0).MaxBy(instancePlaytime => instancePlaytime.YearSeconds);
            return new YearReview(year, inYear.Sum(day => day.Value), inYear.Count(day => day.Value >= ActiveDaySeconds),
                topInstance?.Id, topInstance?.Name, topInstance?.YearSeconds ?? 0, topMonth, topMonthSeconds,
                bestDay.Value > 0 ? bestDay.Key : null, bestDay.Value);
        }

        /// <summary>(laufende Serie, längste Serie) in Tagen. Die laufende zählt auch, wenn heute noch nicht gespielt wurde.</summary>
        private (int Current, int Longest) streaks(IReadOnlyDictionary<string, long> days, DateTime today)
        {
            var active = days.Where(day => day.Value >= ActiveDaySeconds)
                .Select(day => tryParseDay(day.Key, out var date) ? date : (DateTime?)null)
                .OfType<DateTime>()
                .ToHashSet();
            var longest = 0;
            foreach (var date in active.Where(date => !active.Contains(date.AddDays(-1))))
            {
                var length = 1;
                while (active.Contains(date.AddDays(length)))
                {
                    length++;
                }

                longest = Math.Max(longest, length);
            }

            var cursor = active.Contains(today) ? today : today.AddDays(-1);
            var current = 0;
            while (active.Contains(cursor))
            {
                current++;
                cursor = cursor.AddDays(-1);
            }

            return (current, longest);
        }

        private long sumSince(IReadOnlyDictionary<string, long> days, DateTime from)
        {
            var key = from.ToString(DayFormat, CultureInfo.InvariantCulture);
            return days.Where(day => string.CompareOrdinal(day.Key, key) >= 0).Sum(day => day.Value);
        }

        private long sumYear(IReadOnlyDictionary<string, long> days, int year)
        {
            var prefix = year.ToString(CultureInfo.InvariantCulture) + "-";
            return days.Where(day => day.Key.StartsWith(prefix, StringComparison.Ordinal)).Sum(day => day.Value);
        }

        private bool tryParseDay(string day, out DateTime date) =>
            DateTime.TryParseExact(day, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

        /// <summary>Orte einer Instanz mit lesbarem Namen (Weltname bzw. Name aus der Serverliste).</summary>
        private async Task<IReadOnlyList<PlacePlaytime>> placesOf(Instance instance, CancellationToken cancellationToken)
        {
            var log = await _places.Load(instance.Id, cancellationToken);
            if (log.Places.Count == 0)
            {
                return [];
            }

            var worlds = (await _worlds.List(instance.Id, cancellationToken)).ToDictionary(world => world.Folder, StringComparer.OrdinalIgnoreCase);
            var servers = _serverLists.List(instance.Id)
                .GroupBy(server => normalizeAddress(server.Address))
                .ToDictionary(group => group.Key, group => group.First().Name);
            return log.Places.Select(place =>
            {
                var name = place.Kind == "world"
                    ? worlds.TryGetValue(place.Id, out var world) ? world.Name : place.Id
                    : servers.TryGetValue(normalizeAddress(place.Id), out var serverName) ? serverName : place.Id;
                return new PlacePlaytime(place.Kind, place.Id, name, instance.Id, instance.Name, place.Seconds, place.LastPlayed);
            }).ToList();
        }

        private string normalizeAddress(string address)
        {
            var normalized = address.Trim().ToLowerInvariant();
            return normalized.EndsWith(":25565", StringComparison.Ordinal) ? normalized[..^6] : normalized;
        }
    }
}
