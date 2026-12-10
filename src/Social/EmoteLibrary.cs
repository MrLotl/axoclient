using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AxoClient.Common;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    public sealed class EmoteLibrary : IEmoteLibrary
    {
        private readonly AppPaths _paths;
        private readonly IEventHub _events;
        private readonly ITextHelper _textHelper;
        private readonly IJsonHelper _jsonHelper;
        private readonly IPathGuard _pathGuard;
        private readonly IJsonStoreFactory _jsonStoreFactory;
        public const int SlotCount = 8;

        public const int MaxAnimationChars = 200_000;

        private const int MaxFileBytes = 2 * 1024 * 1024;
        private const int MaxEmotes = 60;

        public IReadOnlyList<(string Id, string Name)> BuiltIn { get; } =
        [
            ("wave", "Winken"), ("bow", "Verbeugen"), ("clap", "Klatschen"), ("cheer", "Jubeln"), ("dance", "Tanzen"),
            ("sit", "Hinsetzen"), ("point", "Zeigen"), ("salute", "Salutieren"), ("facepalm", "Facepalm"), ("nod", "Nicken")
        ];

        private readonly IReadOnlyList<string?> _defaultSlots = ["wave", "cheer", "dance", "clap", "sit", "point", "bow", null];

        private readonly JsonStore<EmoteLibraryDocument> _store;

        public async Task<IReadOnlyList<EmoteView>> List(CancellationToken cancellationToken = default)
        {
            var document = await _store.Load(cancellationToken);
            return await document.Emotes.ToAsyncEnumerable().Where(async (EmoteItem emote, CancellationToken _) => System.IO.File.Exists(await filePath(emote)))
                .Select(async (EmoteItem item, CancellationToken _) => await view(item)).ToListAsync();
        }

        public async Task<IReadOnlyList<string?>> Slots(CancellationToken cancellationToken = default)
        {
            var document = await _store.Load(cancellationToken);
            return await normalize(document.Slots, document.Emotes);
        }

        public async Task SetSlots(IReadOnlyList<string?> slots, CancellationToken cancellationToken = default)
        {
            await _store.Update(async document => document.Slots = (await normalize(slots, document.Emotes)).ToList(), cancellationToken);
            _events.Publish("emotes.changed");
        }

        public async Task<IReadOnlyList<EmoteView>> Import(string sourcePath, CancellationToken cancellationToken = default)
        {
            var file = new FileInfo(sourcePath);
            if (!file.Exists || file.Length > MaxFileBytes)
            {
                throw new AxoException("emotes.tooLarge");
            }

            JsonObject root;
            try
            {
                root = JsonNode.Parse(await System.IO.File.ReadAllTextAsync(sourcePath, cancellationToken)) as JsonObject
                       ?? throw new AxoException("emotes.invalidFile");
            }
            catch (JsonException)
            {
                throw new AxoException("emotes.invalidFile");
            }

            var baseName = await _textHelper.Clean(Path.GetFileNameWithoutExtension(sourcePath), 24);
            var found = new List<(string Name, string? Key, JsonObject Animation)>();
            if (root["animations"] is JsonObject animations && animations.Count > 0)
            {
                foreach (var (key, value) in animations)
                {
                    if (value is not JsonObject)
                    {
                        continue;
                    }

                    var single = new JsonObject
                    {
                        ["format_version"] = root["format_version"]?.DeepClone() ?? "1.8.0",
                        ["animations"] = new JsonObject { [key] = value.DeepClone() }
                    };
                    found.Add((await niceName(key, animations.Count == 1 ? baseName : null), key, single));
                }
            }
            else if (root["emote"] is JsonObject)
            {
                var name = root["name"]?.GetValueKind() == JsonValueKind.String ? await _textHelper.Clean(root["name"]!.GetValue<string>(), 24) : baseName;
                found.Add((name is { Length: > 0 } ? name : baseName, null, (JsonObject)root.DeepClone()));
            }
            if (found.Count == 0)
            {
                throw new AxoException("emotes.invalidFile");
            }

            Directory.CreateDirectory(_paths.Emotes);
            var added = new List<EmoteItem>();
            foreach (var (name, key, animation) in found)
            {
                var compact = animation.ToJsonString(_jsonHelper.Compact);
                if (compact.Length > MaxAnimationChars)
                {
                    throw new AxoException("emotes.tooLarge");
                }

                var id = "c_" + (await _textHelper.Sha256Hex(Encoding.UTF8.GetBytes(compact)))[..12];
                await System.IO.File.WriteAllTextAsync(Path.Combine(_paths.Emotes, id + ".json"), compact, cancellationToken);
                var (loop, moving) = await Detect(animation);
                added.Add(new EmoteItem { Id = id, Name = name is { Length: > 0 } ? name : "Emote", File = id + ".json", Animation = key, Loop = loop, Moving = moving });
            }

            await _store.Update(document =>
            {
                foreach (var item in added)
                {
                    document.Emotes.RemoveAll(emote => emote.Id == item.Id);
                    document.Emotes.Insert(0, item);
                }
                if (document.Emotes.Count > MaxEmotes)
                {
                    throw new AxoException("emotes.tooMany");
                }

                return Task.CompletedTask;
            }, cancellationToken);
            _events.Publish("emotes.changed");
            return await added.ToAsyncEnumerable().Select(async (EmoteItem item, CancellationToken _) => await view(item)).ToListAsync();
        }

        public async Task Rename(string id, string name, CancellationToken cancellationToken = default)
        {
            var clean = await _textHelper.Clean(name, 24);
            if (clean.Length == 0)
            {
                throw new AxoException("emotes.nameRequired");
            }

            await _store.Update(document =>
            {
                var item = document.Emotes.FirstOrDefault(emote => emote.Id == id) ?? throw new AxoException("errors.notFound");
                item.Name = clean;
                return Task.CompletedTask;
            }, cancellationToken);
            _events.Publish("emotes.changed");
        }

        public async Task SetOptions(string id, bool loop, bool moving, CancellationToken cancellationToken = default)
        {
            var document = await _store.Load(cancellationToken);
            var item = document.Emotes.FirstOrDefault(emote => emote.Id == id) ?? throw new AxoException("errors.notFound");
            var path = await filePath(item);
            if (System.IO.File.Exists(path) && JsonNode.Parse(await System.IO.File.ReadAllTextAsync(path, cancellationToken)) is JsonObject root)
            {
                await ApplyLoop(root, loop);
                await System.IO.File.WriteAllTextAsync(path, root.ToJsonString(_jsonHelper.Compact), cancellationToken);
            }
            await _store.Update(emoteLibraryDocument =>
            {
                var stored = emoteLibraryDocument.Emotes.FirstOrDefault(emote => emote.Id == id) ?? throw new AxoException("errors.notFound");
                stored.Loop = loop;
                stored.Moving = moving;
                return Task.CompletedTask;
            }, cancellationToken);
            _events.Publish("emotes.changed");
        }

        public async Task Remove(string id, CancellationToken cancellationToken = default)
        {
            EmoteItem? removed = null;
            await _store.Update(document =>
            {
                removed = document.Emotes.FirstOrDefault(emote => emote.Id == id);
                document.Emotes.RemoveAll(emote => emote.Id == id);
                if (document.Slots != null)
                {
                    for (var index = 0; index < document.Slots.Count; index++)
                    {
                        if (document.Slots[index] == id)
                        {
                            document.Slots[index] = null;
                        }
                    }
                }

                return Task.CompletedTask;
            }, cancellationToken);
            if (removed != null && System.IO.File.Exists(await filePath(removed)))
            {
                System.IO.File.Delete(await filePath(removed));
            }

            _events.Publish("emotes.changed");
        }

        private string? _builtInJson;

        public EmoteLibrary(
            AppPaths paths,
            IEventHub events,
            ITextHelper textHelper,
            IJsonHelper jsonHelper,
            IPathGuard pathGuard,
            IJsonStoreFactory jsonStoreFactory)
        {
            _paths = paths;
            _events = events;
            _textHelper = textHelper;
            _jsonHelper = jsonHelper;
            _pathGuard = pathGuard;
            _jsonStoreFactory = jsonStoreFactory;
            _store = _jsonStoreFactory.Create<EmoteLibraryDocument>(paths.Fs, paths.EmoteLibrary);
        }

        public async Task<string?> BuiltInAnimations()
        {
            if (_builtInJson != null)
            {
                return _builtInJson;
            }

            using var stream = typeof(EmoteLibrary).Assembly.GetManifestResourceStream("emotes/builtin.json");
            if (stream == null)
            {
                return null;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            return _builtInJson = await reader.ReadToEndAsync();
        }

        public async Task<(string Json, string? Animation)?> Animation(string id, CancellationToken cancellationToken = default)
        {
            var document = await _store.Load(cancellationToken);
            var item = document.Emotes.FirstOrDefault(emote => emote.Id == id);
            if (item == null || !System.IO.File.Exists(await filePath(item)))
            {
                return null;
            }

            return (await System.IO.File.ReadAllTextAsync(await filePath(item), cancellationToken), item.Animation);
        }

        public async Task<IReadOnlyList<(EmoteItem Item, string Json)>> AllWithAnimations(CancellationToken cancellationToken = default)
        {
            var document = await _store.Load(cancellationToken);
            var result = new List<(EmoteItem, string)>();
            foreach (var item in await document.Emotes.ToAsyncEnumerable().Where(async (EmoteItem emote, CancellationToken _) => System.IO.File.Exists(await filePath(emote))).ToListAsync())
            {
                result.Add((item, await System.IO.File.ReadAllTextAsync(await filePath(item), cancellationToken)));
            }

            return result;
        }

        private Task<EmoteView> view(EmoteItem emote) => Task.FromResult<EmoteView>(new(emote.Id, emote.Name, "imported", emote.CreatedAt, emote.Loop, emote.Moving));

        internal async Task<(bool Loop, bool Moving)> Detect(JsonObject animation)
        {
            Task<bool> Truthy(JsonNode? node) => Task.FromResult(node is JsonValue jsonValue && (
                jsonValue.TryGetValue<bool>(out var value) && value
                || jsonValue.TryGetValue<string>(out var text) && (text.Equals("true", StringComparison.OrdinalIgnoreCase) || text == "hold_on_last_frame")));
            Task<bool> IsLeg(string bone) => Task.FromResult(bone.Contains("leg", StringComparison.OrdinalIgnoreCase));

            if (animation["animations"] is JsonObject animations)
            {
                var otherAnimations = animations.Select(animationPair => animationPair.Value).OfType<JsonObject>().ToList();
                var loop = await otherAnimations.ToAsyncEnumerable().AnyAsync(async (JsonObject animationObject, CancellationToken _) => await Truthy(animationObject["loop"]));
                var legs = await otherAnimations.ToAsyncEnumerable().AnyAsync(async (JsonObject animationObject, CancellationToken _) => animationObject["bones"] is JsonObject bones && await bones.ToAsyncEnumerable().AnyAsync(async (KeyValuePair<string, JsonNode?> bone, CancellationToken _) => await IsLeg(bone.Key)));
                return (loop, !legs);
            }
            if (animation["emote"] is JsonObject emote)
            {
                var loop = await Truthy(emote["isLoop"]);
                var legs = emote["moves"] is JsonArray moves && await moves.OfType<JsonObject>().ToAsyncEnumerable().AnyAsync(async (JsonObject move, CancellationToken _) => await move.ToAsyncEnumerable().AnyAsync(async (KeyValuePair<string, JsonNode?> pair, CancellationToken _) => await IsLeg(pair.Key)));
                return (loop, !legs);
            }
            return (false, false);
        }

        internal Task ApplyLoop(JsonObject animation, bool loop)
        {
            if (animation["animations"] is JsonObject animations)
            {
                foreach (var otherAnimation in animations.Select(animationPair => animationPair.Value).OfType<JsonObject>())
                {
                    var hold = otherAnimation["loop"] is JsonValue loopValue && loopValue.TryGetValue<string>(out var value) && value == "hold_on_last_frame";
                    if (!loop)
                    {
                        otherAnimation.Remove("loop");
                    }
                    else if (!hold)
                    {
                        otherAnimation["loop"] = true;
                    }
                }
            }
            else if (animation["emote"] is JsonObject emote)
            {
                emote["isLoop"] = loop;
            }

            return Task.CompletedTask;
        }

        private async Task<string> filePath(EmoteItem item) => await _pathGuard.Combine(_paths.Emotes, item.File);

        private Task<IReadOnlyList<string?>> normalize(IReadOnlyList<string?>? slots, IEnumerable<EmoteItem> imported)
        {
            if (slots == null)
            {
                return Task.FromResult(_defaultSlots);
            }

            var known = BuiltIn.Select(builtInEmote => builtInEmote.Id).Concat(imported.Select(emote => emote.Id)).ToHashSet();
            var seen = new HashSet<string>();
            var result = new string?[SlotCount];
            for (var index = 0; index < SlotCount && index < slots.Count; index++)
            {
                if (slots[index] is { } id && known.Contains(id) && seen.Add(id))
                {
                    result[index] = id;
                }
            }

            return Task.FromResult<IReadOnlyList<string?>>(result);
        }

        private async Task<string> niceName(string key, string? fallback)
        {
            if (fallback is { Length: > 0 })
            {
                return fallback;
            }

            var last = key.Split('.').Last().Replace('_', ' ').Replace('-', ' ').Trim();
            if (last.Length == 0)
            {
                return "Emote";
            }

            return await _textHelper.Clean(char.ToUpperInvariant(last[0]) + last[1..], 24);
        }
    }
}
