using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
    public sealed partial class KeybindConflicts : IKeybindConflicts
    {
        private const string Unbound = "key.keyboard.unknown";
        private readonly AppPaths _paths;
        private readonly ITextHelper _textHelper;

        public KeybindConflicts(AppPaths paths, ITextHelper textHelper)
        {
            _paths = paths;
            _textHelper = textHelper;
        }

        private Task<string> optionsFile(string instanceId) => Task.FromResult(Path.Combine(_paths.GameDirectory(_textHelper.RequireId(instanceId)), "options.txt"));

        public async Task<IReadOnlyList<KeyConflict>> FindIn(string optionsText) =>
            await optionsText.Split('\n')
                .Select(line => line.TrimEnd('\r'))
                .Where(line => line.StartsWith("key_", StringComparison.Ordinal) && line.IndexOf(':') > 4)
                .Select(line => (Option: line[..line.IndexOf(':')], Key: line[(line.IndexOf(':') + 1)..]))
                .Where(binding => binding.Key.Length > 0 && binding.Key != Unbound)
                .GroupBy(binding => binding.Key)
                .Where(group => group.Count() > 1).ToAsyncEnumerable()
                .Select(async (IGrouping<string, (string Option, string Key)> group, CancellationToken _) => new KeyConflict(group.Key, await group.ToAsyncEnumerable().Select(async ((string Option, string Key) binding, CancellationToken _) => await entryOf(binding.Option)).ToListAsync()))
                .OrderBy(conflict => conflict.Key, StringComparer.Ordinal)
                .ToListAsync();

        public async Task<IReadOnlyList<KeyConflict>> Find(string instanceId)
        {
            var file = await optionsFile(instanceId);
            return File.Exists(file) ? await FindIn(File.ReadAllText(file)) : [];
        }

        public async Task Resolve(string instanceId, IReadOnlyList<KeyChange> changes, CancellationToken cancellationToken)
        {
            var file = await optionsFile(instanceId);
            if (!File.Exists(file))
            {
                throw new AxoException("errors.notFound");
            }

            var wanted = new Dictionary<string, string>();
            foreach (var change in changes)
            {
                if (!change.Option.StartsWith("key_", StringComparison.Ordinal) || !keyName().IsMatch(change.Key))
                {
                    throw new AxoException("errors.invalidInput");
                }
                wanted[change.Option] = change.Key;
            }

            var lines = (await File.ReadAllTextAsync(file, cancellationToken)).Split('\n').Select(line => line.TrimEnd('\r')).ToList();
            for (var i = 0; i < lines.Count; i++)
            {
                var colon = lines[i].IndexOf(':');
                if (colon > 0 && wanted.TryGetValue(lines[i][..colon], out var key))
                {
                    lines[i] = lines[i][..colon] + ":" + key;
                }
            }
            var temp = file + ".tmp";
            await File.WriteAllTextAsync(temp, string.Join('\n', lines), cancellationToken);
            File.Move(temp, file, overwrite: true);
        }

        private Task<KeyBindingEntry> entryOf(string option)
        {
            var action = option[4..];
            var parts = action.Split('.');
            var owner = parts.Length >= 3 && parts[0] == "key" && parts[1] != "hotbar" ? parts[1] : "minecraft";
            return Task.FromResult(new KeyBindingEntry(option, action, owner));
        }

        [GeneratedRegex(@"^key\.(keyboard|mouse)\.[a-z0-9.]{1,40}(:[A-Z]{1,10})?$")]
        private partial Regex keyName();
    }
}
