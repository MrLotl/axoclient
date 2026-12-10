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
    public sealed class InstanceRecipes : IInstanceRecipes
    {
        private const int MaxItems = 500;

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
                Loader = await _loaderNames.ModrinthId(instance.Loader.Type),
                LoaderVersion = instance.Loader.Version,
                Content = await Enum.GetValues<ContentType>().ToAsyncEnumerable().SelectMany<ContentType, (ContentType Type, ContentEntry Entry)>(async (ContentType contentType, CancellationToken _) => (await document.ListOf(contentType)).Select(entry => (Type: contentType, Entry: entry)))
                    .Where(contentItem => contentItem.Entry.Enabled && contentItem.Entry.Source is ContentSource.Modrinth or ContentSource.CurseForge && contentItem.Entry.ProjectId != null
                                && contentItem.Entry.VersionId != null)
                    .Select(async ((ContentType Type, ContentEntry Entry) contentItem, CancellationToken _) => new RecipeContent(contentItem.Type.ToString().ToLowerInvariant(),
                        contentItem.Entry.Source == ContentSource.CurseForge ? "curseforge" : "modrinth", contentItem.Entry.ProjectId!, contentItem.Entry.VersionId!,
                        includeModLock && contentItem.Type == ContentType.Mod && await instance.ModLock.IsLocked(contentItem.Entry)))
                    .ToListAsync(),
                Servers = includeServers ? (await _servers.List(instanceId)).Select(server => new RecipeServer(server.Name, server.Address)).ToList() : [],
                Options = includeOptions ? await readOptions(instanceId, cancellationToken) : null,
                ModLock = includeModLock && instance.ModLock.Active ? instance.ModLock.Level.ToString().ToLowerInvariant() : null
            };
        }

        public async Task<string> Create(InstanceRecipe recipe, JobContext job)
        {
            var instance = await _instances.Create(new CreateInstanceRequest(recipe.Name, recipe.Minecraft, await loaderOf(recipe),
                await _gameVersionHelper.IsSafeVersion(recipe.LoaderVersion) ? recipe.LoaderVersion : null), OriginType.Import, job.Token);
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
            if (instance.ModLock.Active)
            {
                instance.ModLock = new ModLock();
                await _instances.Save(instance, job.Token);
            }

            await changeVersion(instance, recipe, job.Token);

            var wanted = recipe.Content.Take(MaxItems).ToList();
            var wantedKeys = await wanted.ToAsyncEnumerable().Select(async (RecipeContent item, CancellationToken _) => await keyOf(item)).ToHashSetAsync(StringComparer.Ordinal);
            var document = await _content.Sync(instanceId, job.Token);
            foreach (var contentType in Enum.GetValues<ContentType>())
            {
                var obsolete = await (await document.ListOf(contentType)).ToAsyncEnumerable()
                    .Where(async (ContentEntry entry, CancellationToken _) => entry.ProjectId != null && await keyOf(contentType, entry.ProjectId) is var key && previousItems.Contains(key) && !wantedKeys.Contains(key))
                    .Select(entry => entry.File).ToListAsync();
                if (obsolete.Count > 0)
                {
                    await _content.Remove(instanceId, contentType, obsolete, job.Token);
                }
            }

            document = await _content.Sync(instanceId, job.Token);
            var installed = await Enum.GetValues<ContentType>().ToAsyncEnumerable()
                .SelectMany<ContentType, (string Key, ContentEntry Entry)>(async (ContentType contentType, CancellationToken _) => await (await document.ListOf(contentType)).Where(entry => entry.ProjectId != null).ToAsyncEnumerable().Select(async (ContentEntry entry, CancellationToken _) => (Key: await keyOf(contentType, entry.ProjectId!), Entry: entry)).ToListAsync())
                .GroupBy(item => item.Key).ToDictionaryAsync(group => group.Key, group => group.First().Entry);
            var missing = await wanted.ToAsyncEnumerable().Where(async (RecipeContent item, CancellationToken _) => !installed.TryGetValue(await keyOf(item), out var entry) || entry.VersionId != item.VersionId).ToListAsync();
            await install(instanceId, missing, job);

            foreach (var item in await missing.ToAsyncEnumerable().Where(async (RecipeContent item, CancellationToken _) => installed.TryGetValue(await keyOf(item), out var entry) && !entry.Enabled).ToListAsync())
            {
                var contentType = await ParseType(item.Type);
                var updated = (await (await _content.Sync(instanceId, job.Token)).ListOf(contentType)).FirstOrDefault(entry => entry.ProjectId == item.ProjectId);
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

        private async Task removeExtraMods(string instanceId, IReadOnlySet<string> wantedKeys, CancellationToken cancellationToken)
        {
            var extras = await (await _content.Sync(instanceId, cancellationToken)).Mods.ToAsyncEnumerable()
                .Where(async (ContentEntry entry, CancellationToken _) => entry.Source != ContentSource.AxoClient && entry.ProjectId != E4mcProject
                                && (entry.ProjectId == null || !wantedKeys.Contains(await keyOf(ContentType.Mod, entry.ProjectId))))
                .Select(entry => entry.File).ToListAsync();
            if (extras.Count == 0)
            {
                return;
            }

            await _appLog.Info($"Komplett gesperrt: {extras.Count} eigene Mods entfernt ({string.Join(", ", extras.Take(10))})");
            await _content.Remove(instanceId, ContentType.Mod, extras, cancellationToken);
        }

        public async Task<IReadOnlyList<string>> ItemKeys(InstanceRecipe recipe) => await recipe.Content.Take(MaxItems).ToAsyncEnumerable().Select(async (RecipeContent item, CancellationToken _) => await keyOf(item)).Distinct().ToListAsync();

        public Task<string> Serialize(InstanceRecipe recipe) => Task.FromResult(JsonSerializer.Serialize(recipe, _jsonHelper.Compact));

        public Task<InstanceRecipe> Parse(string json)
        {
            try
            {
                return Task.FromResult(JsonSerializer.Deserialize<InstanceRecipe>(json, _jsonHelper.Options) ?? throw new AxoException("inbox.invalid"));
            }
            catch (JsonException exception)
            {
                throw new AxoException("inbox.invalid", inner: exception);
            }
        }

        public Task<ContentType> ParseType(string type) => Task.FromResult(type switch
        {
            "mod" => ContentType.Mod,
            "resourcepack" => ContentType.ResourcePack,
            "shaderpack" => ContentType.ShaderPack,
            _ => throw new AxoException("inbox.invalid")
        });

        public Task<string> RequireSource(string source) =>
            Task.FromResult(source is "modrinth" or "curseforge" ? source : throw new AxoException("inbox.invalid"));

        private Task<string> keyOf(RecipeContent item) => Task.FromResult(item.Type + ":" + item.ProjectId);

        private Task<string> keyOf(ContentType type, string projectId) => Task.FromResult(type.ToString().ToLowerInvariant() + ":" + projectId);

        private Task<LoaderType> loaderOf(InstanceRecipe recipe) => Task.FromResult(recipe.Loader switch
        {
            "fabric" => LoaderType.Fabric,
            "forge" => LoaderType.Forge,
            "neoforge" => LoaderType.NeoForge,
            "quilt" => LoaderType.Quilt,
            _ => LoaderType.Vanilla
        });

        private async Task changeVersion(Instance instance, InstanceRecipe recipe, CancellationToken cancellationToken)
        {
            var loader = await loaderOf(recipe);
            var version = await _gameVersionHelper.IsSafeVersion(recipe.LoaderVersion) ? recipe.LoaderVersion : null;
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
                await job.Report((double)index / items.Count);
                try
                {
                    await _content.Install(instanceId, await ParseType(item.Type), new InstallRequest(await RequireSource(item.Source), item.ProjectId, item.VersionId),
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
            var known = await _servers.NormalizedAddresses(instanceId);
            foreach (var server in await recipe.Servers.Take(MaxServers).ToAsyncEnumerable().Where(async (RecipeServer server, CancellationToken _) => await _serverPing.IsValidAddress(server.Address) && !known.Contains(await _serverPing.Normalize(server.Address))).ToListAsync())
            {
                await _servers.Add(instanceId, await _textHelper.Clean(server.Name, 80) is { Length: > 0 } name ? name : "Server", server.Address);
            }
        }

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
            var path = Path.Combine(await _instances.GameDirectory(instanceId), "options.txt");
            return File.Exists(path) ? await _optionsFile.Filter(await File.ReadAllTextAsync(path, cancellationToken)) : null;
        }

        private async Task writeOptions(string instanceId, string options, CancellationToken cancellationToken) =>
            await File.WriteAllTextAsync(Path.Combine(await _instances.GameDirectory(instanceId), "options.txt"), await _optionsFile.Filter(options), cancellationToken);
    }
}
