using System.Text.Json.Serialization;
using AxoClient.Common;
using AxoClient.DataModel.Content;

namespace AxoClient.DataModel.Instances
{
    public sealed class ModLock
    {
        public ModLockLevel Level { get; set; }

        public List<string> PackMods { get; set; } = [];

        [JsonIgnore]
        public bool Active => Level != ModLockLevel.Off;

        public Task<string> KeyOf(ContentEntry entry) =>
            Task.FromResult(entry.ProjectId is { Length: > 0 } project ? "project:" + project : "file:" + entry.File.ToLowerInvariant());

        public async Task<bool> IsLocked(ContentEntry entry) => entry.Source != ContentSource.AxoClient && Level switch
        {
            ModLockLevel.Full => true,
            ModLockLevel.Pack => PackMods.Contains(await KeyOf(entry)) || PackMods.Contains("file:" + entry.File.ToLowerInvariant()),
            _ => false
        };

        public Task<bool> CanAdd() => Task.FromResult(Level != ModLockLevel.Full);

        public async Task ThrowIfLocked(ContentEntry entry)
        {
            if (await IsLocked(entry))
            {
                throw new AxoException("content.modLock.locked", new() { ["name"] = entry.Name });
            }
        }

        public async Task ThrowIfCannotAdd()
        {
            if (!await CanAdd())
            {
                throw new AxoException("content.modLock.full");
            }
        }

        public async Task SetLevel(ModLockLevel level, IEnumerable<ContentEntry> currentMods, bool adoptCurrent = false)
        {
            if (level == ModLockLevel.Off)
            {
                PackMods = [];
            }
            else if (adoptCurrent || Level == ModLockLevel.Off || PackMods.Count == 0)
            {
                PackMods = await currentMods.Where(currentMod => currentMod.Source != ContentSource.AxoClient).ToAsyncEnumerable().Select(async (ContentEntry item, CancellationToken _) => await KeyOf(item)).Distinct().Order().ToListAsync();
            }

            Level = level;
        }
    }
}
