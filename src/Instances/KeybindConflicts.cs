using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
    /// <summary>
    /// Liest und ändert die Tastenbelegung in options.txt. Ein Konflikt: zwei oder mehr Aktionen mit genau demselben Wert.
    /// Belegungen mit Zusatztaste (NeoForge/Forge schreiben z. B. <c>key.keyboard.r:CONTROL</c>) gelten als eigene Taste.
    /// </summary>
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

        private string optionsFile(string instanceId) => Path.Combine(_paths.GameDirectory(_textHelper.RequireId(instanceId)), "options.txt");

        public IReadOnlyList<KeyConflict> FindIn(string optionsText) =>
            optionsText.Split('\n')
                .Select(line => line.TrimEnd('\r'))
                .Where(line => line.StartsWith("key_", StringComparison.Ordinal) && line.IndexOf(':') > 4)
                .Select(line => (Option: line[..line.IndexOf(':')], Key: line[(line.IndexOf(':') + 1)..]))
                .Where(binding => binding.Key.Length > 0 && binding.Key != Unbound)
                .GroupBy(binding => binding.Key)
                .Where(group => group.Count() > 1)
                .Select(group => new KeyConflict(group.Key, group.Select(binding => entryOf(binding.Option)).ToList()))
                .OrderBy(conflict => conflict.Key, StringComparer.Ordinal)
                .ToList();

        public IReadOnlyList<KeyConflict> Find(string instanceId)
        {
            var file = optionsFile(instanceId);
            return File.Exists(file) ? FindIn(File.ReadAllText(file)) : [];
        }

        public async Task Resolve(string instanceId, IReadOnlyList<KeyChange> changes, CancellationToken cancellationToken)
        {
            var file = optionsFile(instanceId);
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

        /// <summary>"key_key.jump" → Aktion "key.jump" von Minecraft; "key_key.sodium.toggle" → Mod "sodium".</summary>
        private KeyBindingEntry entryOf(string option)
        {
            var action = option[4..];
            var parts = action.Split('.');
            // Minecraft selbst hat nur key.hotbar.1–9 mit mehr als einem Punkt
            var owner = parts.Length >= 3 && parts[0] == "key" && parts[1] != "hotbar" ? parts[1] : "minecraft";
            return new KeyBindingEntry(option, action, owner);
        }

        // Tastennamen wie Minecraft sie schreibt, ggf. mit Zusatztaste (NeoForge/Forge)
        [GeneratedRegex(@"^key\.(keyboard|mouse)\.[a-z0-9.]{1,40}(:[A-Z]{1,10})?$")]
        private partial Regex keyName();
    }
}
