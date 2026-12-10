using System.Globalization;
using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Stats;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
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
                var log = await _jsonStoreFactory.Create<ActivityLog>(_paths.Fs, await _paths.PlaytimeJson(instance.Id)).Load(cancellationToken);
                logs.Add((instance, log));
                places.AddRange(await placesOf(instance, cancellationToken));
            }

            var topPlaces = places.OrderByDescending(place => place.Seconds).Take(MaxPlaces).ToList();
            return await Summarize(logs, topPlaces, DateTime.Today);
        }

        internal async Task<PlaytimeOverview> Summarize(IReadOnlyList<(Instance Instance, ActivityLog Log)> logs, IReadOnlyList<PlacePlaytime> places, DateTime today)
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
                if (await tryParseDay(day, out var date))
                {
                    weekdays[((int)date.DayOfWeek + 6) % 7] += seconds;
                }
            }

            var (current, longest) = await streaks(days, today);
            var instances = await logs.ToAsyncEnumerable()
                .Select(async ((Instance Instance, ActivityLog Log) entry, CancellationToken _) => new InstancePlaytime(entry.Instance.Id, entry.Instance.Name, entry.Log.TotalSeconds,
                    await sumSince(entry.Log.Days, today.AddDays(-29)), await sumYear(entry.Log.Days, today.Year), entry.Log.LastPlayed))
                .Where(instancePlaytime => instancePlaytime.TotalSeconds > 0)
                .OrderByDescending(instancePlaytime => instancePlaytime.TotalSeconds)
                .ToListAsync();
            var firstPlayed = logs.Select(entry => entry.Log.FirstPlayed).Where(day => day != null).Order(StringComparer.Ordinal).FirstOrDefault();
            return new PlaytimeOverview(
                logs.Sum(entry => entry.Log.TotalSeconds),
                await sumSince(days, today.AddDays(-6)),
                await sumSince(days, today.AddDays(-29)),
                days.Count(day => day.Value >= ActiveDaySeconds),
                current,
                longest,
                firstPlayed,
                days,
                weekdays,
                instances,
                places,
                await yearReview(days, instances, today.Year));
        }

        private async Task<YearReview> yearReview(IReadOnlyDictionary<string, long> days, IReadOnlyList<InstancePlaytime> instances, int year)
        {
            var prefix = year.ToString(CultureInfo.InvariantCulture) + "-";
            var inYear = days.Where(day => day.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            var months = new long[12];
            foreach (var (day, seconds) in inYear)
            {
                if (await tryParseDay(day, out var date))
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

        private async Task<(int Current, int Longest)> streaks(IReadOnlyDictionary<string, long> days, DateTime today)
        {
            var active = new HashSet<DateTime>();
            foreach (var day in days.Where(day => day.Value >= ActiveDaySeconds))
            {
                if (await tryParseDay(day.Key, out var date))
                {
                    active.Add(date);
                }
            }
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

        private Task<long> sumSince(IReadOnlyDictionary<string, long> days, DateTime from)
        {
            var key = from.ToString(DayFormat, CultureInfo.InvariantCulture);
            return Task.FromResult(days.Where(day => string.CompareOrdinal(day.Key, key) >= 0).Sum(day => day.Value));
        }

        private Task<long> sumYear(IReadOnlyDictionary<string, long> days, int year)
        {
            var prefix = year.ToString(CultureInfo.InvariantCulture) + "-";
            return Task.FromResult(days.Where(day => day.Key.StartsWith(prefix, StringComparison.Ordinal)).Sum(day => day.Value));
        }

        private Task<bool> tryParseDay(string day, out DateTime date) =>
            Task.FromResult(DateTime.TryParseExact(day, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date));

        private async Task<IReadOnlyList<PlacePlaytime>> placesOf(Instance instance, CancellationToken cancellationToken)
        {
            var log = await _places.Load(instance.Id, cancellationToken);
            if (log.Places.Count == 0)
            {
                return [];
            }

            var worlds = (await _worlds.List(instance.Id, cancellationToken)).ToDictionary(world => world.Folder, StringComparer.OrdinalIgnoreCase);
            var servers = await (await _serverLists.List(instance.Id)).ToAsyncEnumerable()
                .GroupBy(async (ServerEntry server, CancellationToken _) => await normalizeAddress(server.Address))
                .ToDictionaryAsync(group => group.Key, group => group.First().Name);
            return await log.Places.ToAsyncEnumerable().Select(async (PlaceEntry place, CancellationToken _) =>
            {
                var name = place.Kind == "world"
                    ? worlds.TryGetValue(place.Id, out var world) ? world.Name : place.Id
                    : servers.TryGetValue(await normalizeAddress(place.Id), out var serverName) ? serverName : place.Id;
                return new PlacePlaytime(place.Kind, place.Id, name, instance.Id, instance.Name, place.Seconds, place.LastPlayed);
            }).ToListAsync();
        }

        private Task<string> normalizeAddress(string address)
        {
            var normalized = address.Trim().ToLowerInvariant();
            return Task.FromResult(normalized.EndsWith(":25565", StringComparison.Ordinal) ? normalized[..^6] : normalized);
        }
    }
}
