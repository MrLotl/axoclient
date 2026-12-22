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

        public string KeyOf(ContentEntry entry) =>
            entry.ProjectId is { Length: > 0 } project ? "project:" + project : "file:" + entry.File.ToLowerInvariant();

        public bool IsLocked(ContentEntry entry) => entry.Source != ContentSource.AxoClient && Level switch
        {
            ModLockLevel.Full => true,
            ModLockLevel.Pack => PackMods.Contains(KeyOf(entry)) || PackMods.Contains("file:" + entry.File.ToLowerInvariant()),
            _ => false
        };

        public bool CanAdd() => Level != ModLockLevel.Full;

        public void ThrowIfLocked(ContentEntry entry)
        {
            if (IsLocked(entry))
            {
                throw new AxoException("content.modLock.locked", new() { ["name"] = entry.Name });
            }
        }

        public void ThrowIfCannotAdd()
        {
            if (!CanAdd())
            {
                throw new AxoException("content.modLock.full");
            }
        }

        public void SetLevel(ModLockLevel level, IEnumerable<ContentEntry> currentMods, bool adoptCurrent = false)
        {
            if (level == ModLockLevel.Off)
            {
                PackMods = [];
            }
            else if (adoptCurrent || Level == ModLockLevel.Off || PackMods.Count == 0)
            {
                PackMods = currentMods.Where(currentMod => currentMod.Source != ContentSource.AxoClient).Select(item => KeyOf(item)).Distinct().Order().ToList();
            }

            Level = level;
        }
    }
}
