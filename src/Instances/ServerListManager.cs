using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
    public sealed class ServerListManager : IServerListManager
    {
        private readonly AppPaths _paths;
        private readonly ITextHelper _textHelper;
        private readonly IAppLog _appLog;
        private readonly INbtReader _nbtReader;
        private readonly IServerPing _serverPing;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public ServerListManager(
            AppPaths paths,
            ITextHelper textHelper,
            IAppLog appLog,
            INbtReader nbtReader,
            IServerPing serverPing)
        {
            _paths = paths;
            _textHelper = textHelper;
            _appLog = appLog;
            _nbtReader = nbtReader;
            _serverPing = serverPing;
        }

        private string getFile(string id) => Path.Combine(_paths.GameDirectory(_textHelper.RequireId(id)), "servers.dat");

        public async Task<IReadOnlyList<ServerEntry>> List(string instanceId)
        {
            var list = readList(instanceId);
            return await list.ToAsyncEnumerable().Select(async (object tag, int index, CancellationToken _) => await toEntry(instanceId, index, (NbtCompound)tag)).ToListAsync();
        }

        public async Task<IReadOnlySet<string>> NormalizedAddresses(string instanceId) =>
            await (await List(instanceId)).ToAsyncEnumerable().Select(async (ServerEntry server, CancellationToken _) => await _serverPing.Normalize(server.Address)).ToHashSetAsync();

        private async Task<ServerEntry> toEntry(string instanceId, int index, NbtCompound nbtCompound)
        {
            var icon = nbtCompound.Get<string>("icon");
            return new ServerEntry(index, await _textHelper.Clean(nbtCompound.Get<string>("name"), 80), await _textHelper.Clean(nbtCompound.Get<string>("ip"), 255),
                icon is { Length: > 0 } ? $"/axo/server-icon/{instanceId}/{index}" : null,
                nbtCompound.TryGetValue("acceptTextures", out var acceptTextures) && acceptTextures is sbyte flagValue && flagValue != 0);
        }

        public byte[]? Icon(string instanceId, int index)
        {
            var list = readList(instanceId);
            if (index < 0 || index >= list.Count || ((NbtCompound)list[index]).Get<string>("icon") is not { Length: > 0 } icon)
            {
                return null;
            }

            try
            {
                return Convert.FromBase64String(icon);
            }
            catch (FormatException)
            {
                return null;
            }
        }

        public async Task Add(string instanceId, string name, string address, int? atIndex = null)
        {
            await validate(name, address);
            await change(instanceId, async list =>
            {
                var entry = new NbtCompound { ["name"] = await _textHelper.Clean(name, 80), ["ip"] = address.Trim() };
                if (atIndex is { } insertIndex && insertIndex >= 0 && insertIndex <= list.Count)
                {
                    list.Insert(insertIndex, entry);
                }
                else
                {
                    list.Add(entry);
                }
            });
        }

        public async Task Edit(string instanceId, int index, string name, string address)
        {
            await validate(name, address);
            await change(instanceId, async list =>
            {
                var entry = await get(list, index);
                if (entry.Get<string>("ip") != address.Trim())
                {
                    entry.Remove("icon");
                }

                entry["name"] = await _textHelper.Clean(name, 80);
                entry["ip"] = address.Trim();
            });
        }

        public Task Remove(string instanceId, int index) => change(instanceId, async list =>
        {
            await get(list, index);
            list.RemoveAt(index);
        });

        public Task Move(string instanceId, int from, int to) => change(instanceId, async list =>
        {
            var entry = await get(list, from);
            list.RemoveAt(from);
            list.Insert(Math.Clamp(to, 0, list.Count), entry);
        });

        public Task Replace(string instanceId, IReadOnlyList<(string Name, string Address)> servers) => change(instanceId, async list =>
        {
            var existing = new Dictionary<string, NbtCompound>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in list.OfType<NbtCompound>())
            {
                if (entry.Get<string>("ip") is { } ip)
                {
                    existing.TryAdd(ip.Trim(), entry);
                }
            }

            list.Clear();
            foreach (var (name, address) in servers.Take(500))
            {
                var cleanName = await _textHelper.Clean(name, 80);
                if (cleanName.Length == 0 || !await _serverPing.IsValidAddress(address))
                {
                    continue;
                }

                var entry = existing.Remove(address.Trim(), out var known) ? known : new NbtCompound { ["ip"] = address.Trim() };
                entry["name"] = cleanName;
                list.Add(entry);
            }
        });

        private Task<NbtCompound> get(NbtList list, int index) =>
            Task.FromResult(index >= 0 && index < list.Count ? (NbtCompound)list[index] : throw new AxoException("errors.notFound"));

        private async Task validate(string name, string address)
        {
            if ((await _textHelper.Clean(name, 80)).Length == 0)
            {
                throw new AxoException("servers.nameMissing");
            }

            if (!await _serverPing.IsValidAddress(address))
            {
                throw new AxoException("servers.addressInvalid");
            }
        }

        private NbtList readList(string instanceId)
        {
            var file = getFile(instanceId);
            if (!System.IO.File.Exists(file))
            {
                return new NbtList(10);
            }

            try
            {
                return _nbtReader.ReadFile(file).Get<NbtList>("servers") ?? new NbtList(10);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or EndOfStreamException)
            {
                _appLog.Warn("servers.dat nicht lesbar", exception);
                return new NbtList(10);
            }
        }

        private async Task change(string instanceId, Func<NbtList, Task> change)
        {
            await _lock.WaitAsync();
            try
            {
                var file = getFile(instanceId);
                NbtCompound root;
                try
                {
                    root = System.IO.File.Exists(file) ? _nbtReader.ReadFile(file) : new NbtCompound();
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or EndOfStreamException)
                {
                    root = new NbtCompound();
                }
                var list = root.Get<NbtList>("servers") ?? new NbtList(10);
                await change(list);
                root["servers"] = list;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await _nbtReader.WriteFile(file, root);
            }
            finally
            {
                _lock.Release();
            }
        }
    }
}
