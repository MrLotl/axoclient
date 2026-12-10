using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Settings.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    public sealed class NotificationManager : INotificationManager
    {
        private readonly ISettingsManager _settings;
        private readonly IEventHub _events;
        private readonly List<NotificationItem> _local = [];
        private readonly Lock _lock = new();
        private List<NotificationItem> _remote = [];
        private readonly HashSet<string> _known = [];
        private readonly JsonStore<NotificationDocument> _store;
        private readonly IAppLog _appLog;
        private readonly SemaphoreSlim _saveLock = new(1, 1);
        private readonly Dictionary<string, long> _processed = [];

        public NotificationManager(ISettingsManager settings, IEventHub events, AppPaths paths, IJsonStoreFactory jsonStoreFactory, IAppLog appLog)
        {
            _settings = settings;
            _events = events;
            _appLog = appLog;
            _store = jsonStoreFactory.Create<NotificationDocument>(paths.Fs, paths.NotificationsJson);
        }

        public async Task Load(CancellationToken cancellationToken = default)
        {
            var document = await _store.Load(cancellationToken);
            lock (_lock)
            {
                var oldest = DateTimeOffset.Now.AddDays(-30);
                var known = _local.Select(item => item.Id).ToHashSet();
                _local.InsertRange(0, document.Local.Where(item => item.Created > oldest && !known.Contains(item.Id)).Select(item => item with { Data = plain(item.Data) }));
                foreach (var (account, number) in document.Processed)
                {
                    _processed[account] = Math.Max(number, _processed.GetValueOrDefault(account));
                }
            }
            _events.Publish("notifications.changed", new { unread = UnreadCount });
        }

        private Dictionary<string, object?>? plain(Dictionary<string, object?>? data) =>
            data?.ToDictionary(entry => entry.Key, entry => entry.Value is JsonElement { ValueKind: JsonValueKind.String } element ? element.GetString() : entry.Value);

        private Task save()
        {
            _ = saveNow();
            return Task.CompletedTask;
        }

        private async Task saveNow()
        {
            await _saveLock.WaitAsync();
            try
            {
                NotificationDocument document;
                lock (_lock)
                {
                    document = new NotificationDocument { Local = [.. _local], Processed = new Dictionary<string, long>(_processed) };
                }

                await _store.Save(document);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _appLog.Warn("Benachrichtigungen speichern", exception);
            }
            finally
            {
                _saveLock.Release();
            }
        }

        public async Task<IReadOnlyList<ServiceNotification>> TakeUnprocessed(string account, IReadOnlyCollection<ServiceNotification> remote)
        {
            var numbered = remote.Select(notification => (Number: long.TryParse(notification.Id, out var number) ? number : 0, Notification: notification))
                .Where(item => item.Number > 0).OrderBy(item => item.Number).ToList();
            List<ServiceNotification> fresh;
            lock (_lock)
            {
                fresh = _processed.TryGetValue(account, out var last)
                    ? numbered.Where(item => item.Number > last).Select(item => item.Notification).ToList()
                    : numbered.Where(item => !item.Notification.Read).Select(item => item.Notification).ToList();
                var highest = numbered.Count > 0 ? numbered[^1].Number : 0;
                if (_processed.ContainsKey(account) && highest <= last)
                {
                    return fresh;
                }

                _processed[account] = Math.Max(highest, last);
            }
            await save();
            return fresh;
        }

        public async Task RemoveByPrefix(string prefix)
        {
            int removed;
            lock (_lock)
            {
                removed = _local.RemoveAll(notification => notification.Id.StartsWith(prefix, StringComparison.Ordinal));
            }

            if (removed > 0)
            {
                await save();
                _events.Publish("notifications.changed", new { unread = UnreadCount });
            }
        }

        public Task ClearRemote()
        {
            lock (_lock)
            {
                _remote = [];
            }

            _events.Publish("notifications.changed", new { unread = UnreadCount });
            return Task.CompletedTask;
        }

        public Func<bool> IsInBackground { get; set; } = () => false;
        public Func<bool> IsPlaying { get; set; } = () => false;

        public Action<NotificationItem>? ShowToast { get; set; }

        public IReadOnlyList<NotificationItem> All
        {
            get
            {
                lock (_lock)
                {
                    return _local.Concat(_remote).OrderByDescending(notification => notification.Created).Take(100).ToList();
                }
            }
        }

        public int UnreadCount
        {
            get
            {
                lock (_lock)
                {
                    return _local.Count(notification => !notification.Read) + _remote.Count(notification => !notification.Read);
                }
            }
        }

        public async Task Add(string type, TextRef text, Dictionary<string, object?>? data = null, string? dedupeKey = null)
        {
            var item = new NotificationItem(dedupeKey ?? Guid.NewGuid().ToString("N")[..12], type, text, DateTimeOffset.Now, false, data);
            if (showInBell(type))
            {
                lock (_lock)
                {
                    if (dedupeKey != null)
                    {
                        _local.RemoveAll(notification => notification.Id == dedupeKey);
                    }

                    _local.Add(item);
                    if (_local.Count > 100)
                    {
                        _local.RemoveAt(0);
                    }
                }
                await save();
                await publish(item);
            }

            await showToastIfWanted(item);
        }

        public async Task ApplyRemote(IEnumerable<ServiceNotification> remote)
        {
            var fresh = new List<NotificationItem>();
            lock (_lock)
            {
                _remote = remote.Select(notification =>
                {
                    var item = new NotificationItem("s:" + notification.Id, notification.Kind, new TextRef("notifications." + notification.Kind, notification.Data),
                        DateTimeOffset.FromUnixTimeMilliseconds(notification.Created), notification.Read, notification.Data, true);
                    if (_known.Add(item.Id) && !notification.Read)
                    {
                        fresh.Add(item);
                    }

                    return item;
                }).Where(notification => showInBell(notification.Type)).ToList();
            }

            var published = false;
            foreach (var item in fresh)
            {
                if (showInBell(item.Type))
                {
                    await publish(item);
                    published = true;
                }

                await showToastIfWanted(item);
            }

            if (!published)
            {
                _events.Publish("notifications.changed", new { unread = UnreadCount });
            }
        }

        public async Task MarkAllRead()
        {
            lock (_lock)
            {
                for (var index = 0; index < _local.Count; index++)
                {
                    _local[index] = _local[index] with { Read = true };
                }

                _remote = _remote.Select(notification => notification with { Read = true }).ToList();
            }
            await save();
            _events.Publish("notifications.changed", new { unread = 0 });
        }

        public async Task RemoveForInstance(string instanceId)
        {
            lock (_lock)
            {
                _local.RemoveAll(notification => notification.Data?.GetValueOrDefault("instanceId") is string id && id == instanceId);
            }

            await save();

            _events.Publish("notifications.changed", new { unread = UnreadCount });
        }

        public async Task Remove(string id)
        {
            lock (_lock)
            {
                _local.RemoveAll(notification => notification.Id == id);
                _remote.RemoveAll(notification => notification.Id == id);
            }
            await save();
            _events.Publish("notifications.changed", new { unread = UnreadCount });
        }

        private bool showInBell(string type) => _settings.Current.Notifications.Types.IsEnabled(type);

        private Task publish(NotificationItem item)
        {
            _events.Publish("notification.new", item);
            _events.Publish("notifications.changed", new { unread = UnreadCount });
            return Task.CompletedTask;
        }

        private Task showToastIfWanted(NotificationItem item)
        {
            var notifications = _settings.Current.Notifications;
            if (!notifications.WindowsToasts || !notifications.ToastTypes.IsEnabled(item.Type) || !IsInBackground())
            {
                return Task.CompletedTask;
            }

            if (notifications.QuietWhilePlaying && IsPlaying() && !(item.Type == "invite" && notifications.InvitesWhilePlaying))
            {
                return Task.CompletedTask;
            }

            ShowToast?.Invoke(item);
            return Task.CompletedTask;
        }
    }
}
