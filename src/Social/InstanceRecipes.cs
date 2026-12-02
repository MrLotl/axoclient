using System.Text.Json;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Social;
using AxoClient.Game.Contract;
using AxoClient.Instances.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>Rezepte von Instanzen bauen und anwenden (verschickte Instanzen und geteilte Instanzen).</summary>
    public sealed class InstanceRecipes : IInstanceRecipes
    {
        private const int MaxItems = 500;

        /// <summary>e4mc (Modrinth) für "Nachjoinen" legt der Launcher selbst in die Instanz.</summary>
        private const string E4mcProject = "qANg5Jrr";
        private const int MaxServers = 50;
        private readonly IInstanceManager _instances;
        private readonly IContentManager _content;
        private readonly ILoaderManager _loaders;
        private readonly IServerListManager _servers;
        private readonly IServerPing _serverPing;
        private readonly ILoaderNames _loaderNames;
        private readonly IOptionsFile _optionsFile;
        private readonly IGameVersionHelper _gameVersionHelper;
        private readonly ITextHelper _textHelper;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;

        public InstanceRecipes(
            IInstanceManager instances,
            IContentManager content,
            ILoaderManager loaders,
            IServerListManager servers,
            IServerPing serverPing,
            ILoaderNames loaderNames,
            IOptionsFile optionsFile,
            IGameVersionHelper gameVersionHelper,
            ITextHelper textHelper,
            IJsonHelper jsonHelper,
            IAppLog appLog)
        {
            _instances = instances;
            _content = content;
            _loaders = loaders;
            _servers = servers;
            _serverPing = serverPing;
            _loaderNames = loaderNames;
            _optionsFile = optionsFile;
            _gameVersionHelper = gameVersionHelper;
            _textHelper = textHelper;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
        }

        public async Task<InstanceRecipe> Build(string instanceId, bool includeServers, bool includeOptions, bool includeModLock,
            CancellationToken cancellationToken)
        {
            var instance = await _instances.Get(instanceId, cancellationToken);
            var document = await _content.Sync(instanceId, cancellationToken);
            return new InstanceRecipe
            {
                Name = instance.Name,
                Minecraft = instance.Minecraft.Version,
                Loader = _loaderNames.ModrinthId(instance.Loader.Type),
                LoaderVersion = instance.Loader.Version,
                // Lokale Dateien ohne bekannte Quelle und die AxoClient-Mod werden nie mitgeschickt
                Content = Enum.GetValues<ContentType>().SelectMany(contentType => document.ListOf(contentType).Select(entry => (Type: contentType, Entry: entry)))
                    .Where(contentItem => contentItem.Entry.Enabled && contentItem.Entry.Source is ContentSource.Modrinth or ContentSource.CurseForge && contentItem.Entry.ProjectId != null
                                && contentItem.Entry.VersionId != null)
                    .Select(contentItem => new RecipeContent(contentItem.Type.ToString().ToLowerInvariant(),
                        contentItem.Entry.Source == ContentSource.CurseForge ? "curseforge" : "modrinth", contentItem.Entry.ProjectId!, contentItem.Entry.VersionId!,
                        includeModLock && contentItem.Type == ContentType.Mod && instance.ModLock.IsLocked(contentItem.Entry)))
                    .ToList(),
                Servers = includeServers ? _servers.List(instanceId).Select(server => new RecipeServer(server.Name, server.Address)).ToList() : [],
                Options = includeOptions ? await readOptions(instanceId, cancellationToken) : null,
                ModLock = includeModLock && instance.ModLock.Active ? instance.ModLock.Level.ToString().ToLowerInvariant() : null
            };
        }

        public async Task<string> Create(InstanceRecipe recipe, JobContext job)
        {
            var instance = await _instances.Create(new CreateInstanceRequest(recipe.Name, recipe.Minecraft, loaderOf(recipe),
                _gameVersionHelper.IsSafeVersion(recipe.LoaderVersion) ? recipe.LoaderVersion : null), OriginType.Import, job.Token);
            await install(instance.Id, recipe.Content.Take(MaxItems).ToList(), job);
            await addServers(instance.Id, recipe);
            if (recipe.Options != null)
            {
                await writeOptions(instance.Id, recipe.Options, job.Token);
            }

            await applyModLock(instance.Id, recipe, job.Token);
            return instance.Id;
        }

        public async Task Apply(string instanceId, InstanceRecipe recipe, IReadOnlyCollection<string> previousItems, JobContext job)
        {
            var instance = await _instances.Get(instanceId, job.Token);
            // Der Mod-Schutz gilt gegenüber dem Spieler, nicht gegenüber dem Host; am Ende kommt der neue Stand
            if (instance.ModLock.Active)
            {
                instance.ModLock = new ModLock();
                await _instances.Save(instance, job.Token);
            }

            await changeVersion(instance, recipe, job.Token);

            var wanted = recipe.Content.Take(MaxItems).ToList();
            var wantedKeys = wanted.Select(keyOf).ToHashSet(StringComparer.Ordinal);
            var document = await _content.Sync(instanceId, job.Token);
            foreach (var contentType in Enum.GetValues<ContentType>())
            {
                var obsolete = document.ListOf(contentType)
                    .Where(entry => entry.ProjectId != null && keyOf(contentType, entry.ProjectId) is var key && previousItems.Contains(key) && !wantedKeys.Contains(key))
                    .Select(entry => entry.File).ToList();
                if (obsolete.Count > 0)
                {
                    await _content.Remove(instanceId, contentType, obsolete, job.Token);
                }
            }

            document = await _content.Sync(instanceId, job.Token);
            var installed = Enum.GetValues<ContentType>()
                .SelectMany(contentType => document.ListOf(contentType).Where(entry => entry.ProjectId != null).Select(entry => (Key: keyOf(contentType, entry.ProjectId!), Entry: entry)))
                .GroupBy(item => item.Key).ToDictionary(group => group.Key, group => group.First().Entry);
            var missing = wanted.Where(item => !installed.TryGetValue(keyOf(item), out var entry) || entry.VersionId != item.VersionId).ToList();
            await install(instanceId, missing, job);

            // Was der Spieler abgeschaltet hatte, bleibt auch nach dem Update abgeschaltet
            foreach (var item in missing.Where(item => installed.TryGetValue(keyOf(item), out var entry) && !entry.Enabled))
            {
                var contentType = ParseType(item.Type);
                var updated = (await _content.Sync(instanceId, job.Token)).ListOf(contentType).FirstOrDefault(entry => entry.ProjectId == item.ProjectId);
                if (updated is { Enabled: true })
                {
                    await _content.SetEnabled(instanceId, contentType, updated.File, false, job.Token);
                }
            }

            if (recipe.ModLock == "full")
            {
                await removeExtraMods(instanceId, wantedKeys, job.Token);
            }

            await addServers(instanceId, recipe);
            await applyModLock(instanceId, recipe, job.Token);
        }

        /// <summary>
        /// Komplett gesperrt heißt: nur die Mods des Hosts. Eigene Zusatz-Mods des Spielers kommen in den Papierkorb (statt
        /// mitgesperrt zu werden); die AxoClient-Mod und e4mc (Nachjoinen) gehören zum Launcher und bleiben.
        /// </summary>
        private async Task removeExtraMods(string instanceId, IReadOnlySet<string> wantedKeys, CancellationToken cancellationToken)
        {
            var extras = (await _content.Sync(instanceId, cancellationToken)).Mods
                .Where(entry => entry.Source != ContentSource.AxoClient && entry.ProjectId != E4mcProject
                                && (entry.ProjectId == null || !wantedKeys.Contains(keyOf(ContentType.Mod, entry.ProjectId))))
                .Select(entry => entry.File).ToList();
            if (extras.Count == 0)
            {
                return;
            }

            _appLog.Info($"Komplett gesperrt: {extras.Count} eigene Mods entfernt ({string.Join(", ", extras.Take(10))})");
            await _content.Remove(instanceId, ContentType.Mod, extras, cancellationToken);
        }

        public IReadOnlyList<string> ItemKeys(InstanceRecipe recipe) => recipe.Content.Take(MaxItems).Select(keyOf).Distinct().ToList();

        public string Serialize(InstanceRecipe recipe) => JsonSerializer.Serialize(recipe, _jsonHelper.Compact);

        public InstanceRecipe Parse(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<InstanceRecipe>(json, _jsonHelper.Options) ?? throw new AxoException("inbox.invalid");
            }
            catch (JsonException exception)
            {
                throw new AxoException("inbox.invalid", inner: exception);
            }
        }

        public ContentType ParseType(string type) => type switch
        {
            "mod" => ContentType.Mod,
            "resourcepack" => ContentType.ResourcePack,
            "shaderpack" => ContentType.ShaderPack,
            _ => throw new AxoException("inbox.invalid")
        };

        public string RequireSource(string source) =>
            source is "modrinth" or "curseforge" ? source : throw new AxoException("inbox.invalid");

        private string keyOf(RecipeContent item) => item.Type + ":" + item.ProjectId;

        private string keyOf(ContentType type, string projectId) => type.ToString().ToLowerInvariant() + ":" + projectId;

        private LoaderType loaderOf(InstanceRecipe recipe) => recipe.Loader switch
        {
            "fabric" => LoaderType.Fabric,
            "forge" => LoaderType.Forge,
            "neoforge" => LoaderType.NeoForge,
            "quilt" => LoaderType.Quilt,
            _ => LoaderType.Vanilla
        };

        private async Task changeVersion(Instance instance, InstanceRecipe recipe, CancellationToken cancellationToken)
        {
            var loader = loaderOf(recipe);
            var version = _gameVersionHelper.IsSafeVersion(recipe.LoaderVersion) ? recipe.LoaderVersion : null;
            if (instance.Minecraft.Version == recipe.Minecraft && instance.Loader.Type == loader && (version == null || instance.Loader.Version == version))
            {
                return;
            }

            if (loader != LoaderType.Vanilla && version == null)
            {
                version = await _loaders.ResolveVersion(loader, recipe.Minecraft, null, cancellationToken);
            }

            await _instances.Update(instance.Id, new InstanceUpdate(MinecraftVersion: recipe.Minecraft, Loader: loader, LoaderVersion: version), cancellationToken);
        }

        private async Task install(string instanceId, IReadOnlyList<RecipeContent> items, JobContext job)
        {
            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                job.Report((double)index / items.Count);
                try
                {
                    await _content.Install(instanceId, ParseType(item.Type), new InstallRequest(RequireSource(item.Source), item.ProjectId, item.VersionId),
                        job.Sub((double)index / items.Count, (double)(index + 1) / items.Count), ignoreModLock: true);
                }
                catch (AxoException exception)
                {
                    _appLog.Warn($"Inhalt aus Paket übersprungen: {item.ProjectId}", exception);
                }
            }
        }

        private async Task addServers(string instanceId, InstanceRecipe recipe)
        {
            var known = _servers.NormalizedAddresses(instanceId);
            foreach (var server in recipe.Servers.Take(MaxServers).Where(server => _serverPing.IsValidAddress(server.Address) && !known.Contains(_serverPing.Normalize(server.Address))))
            {
                await _servers.Add(instanceId, _textHelper.Clean(server.Name, 80) is { Length: > 0 } name ? name : "Server", server.Address);
            }
        }

        /// <summary>Mod-Schutz des Absenders übernehmen: gesperrt sind genau die Mods, die bei ihm zum Pack gehörten.</summary>
        private async Task applyModLock(string instanceId, InstanceRecipe recipe, CancellationToken cancellationToken)
        {
            if (recipe.ModLock is not ("pack" or "full"))
            {
                return;
            }

            var instance = await _instances.Get(instanceId, cancellationToken);
            instance.ModLock = new ModLock
            {
                Level = recipe.ModLock == "full" ? ModLockLevel.Full : ModLockLevel.Pack,
                PackMods = recipe.Content.Take(MaxItems).Where(item => item.Pack && item.Type == "mod").Select(item => "project:" + item.ProjectId).Distinct().ToList()
            };
            await _instances.Save(instance, cancellationToken);
        }

        private async Task<string?> readOptions(string instanceId, CancellationToken cancellationToken)
        {
            var path = Path.Combine(_instances.GameDirectory(instanceId), "options.txt");
            return File.Exists(path) ? _optionsFile.Filter(await File.ReadAllTextAsync(path, cancellationToken)) : null;
        }

        private async Task writeOptions(string instanceId, string options, CancellationToken cancellationToken) =>
            await File.WriteAllTextAsync(Path.Combine(_instances.GameDirectory(instanceId), "options.txt"), _optionsFile.Filter(options), cancellationToken);
    }
}
