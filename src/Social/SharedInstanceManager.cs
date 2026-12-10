using System.Text;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Social;
using AxoClient.Instances.Contract;
using AxoClient.Launch.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    public sealed class SharedInstanceManager : ISharedInstanceManager
    {
        private readonly IOnlineClient _client;
        private readonly ISocialManager _social;
        private readonly IInstanceRecipes _recipes;
        private readonly IInstanceManager _instances;
        private readonly IGameLauncher _games;
        private readonly IJobManager _jobs;
        private readonly IEventHub _events;
        private readonly IUuidHelper _uuidHelper;
        private readonly ITextHelper _textHelper;
        private readonly IAppLog _appLog;
        private readonly ISealedContent _sealed;
        private readonly SemaphoreSlim _updateLock = new(1, 1);
        private readonly HashSet<string> _failed = [];
        private IReadOnlyList<SharedPack> _packs = [];

        public SharedInstanceManager(
            IOnlineClient client,
            ISocialManager social,
            IInstanceRecipes recipes,
            IInstanceManager instances,
            IGameLauncher games,
            IJobManager jobs,
            IEventHub events,
            IUuidHelper uuidHelper,
            ITextHelper textHelper,
            ISealedContent sealedContent,
            IAppLog appLog)
        {
            _sealed = sealedContent;
            _client = client;
            _social = social;
            _recipes = recipes;
            _instances = instances;
            _games = games;
            _jobs = jobs;
            _events = events;
            _uuidHelper = uuidHelper;
            _textHelper = textHelper;
            _appLog = appLog;
            social.Synced += onSynced;
            social.Reset += () => _ = setPacks([]);
            games.GameExited += value => _ = onGameExited();
        }

        public async Task<IReadOnlyList<SharedPackView>> List(CancellationToken cancellationToken)
        {
            var links = await linkedInstances(cancellationToken);
            return _packs.Select(pack =>
            {
                var instance = links.GetValueOrDefault(pack.Id);
                return new SharedPackView(pack, instance?.Id, instance?.Shared?.Revision ?? 0);
            }).ToList();
        }

        public async Task<bool> HasChanges(string instanceId, CancellationToken cancellationToken)
        {
            var instance = await _instances.Get(instanceId, cancellationToken);
            if (instance.Shared is not { Owner: true } link)
            {
                return false;
            }

            var recipe = await _recipes.Build(instanceId, includeServers: true, includeOptions: false, includeModLock: true, cancellationToken);
            return link.Fingerprint != await fingerprint(recipe);
        }

        public async Task Publish(string instanceId, string? note, CancellationToken cancellationToken)
        {
            var account = await requireAccount();
            var instance = await _instances.Get(instanceId, cancellationToken);
            if (instance.Shared is { Owner: false })
            {
                throw new AxoException("packs.notOwner");
            }

            var recipe = await _recipes.Build(instanceId, includeServers: true, includeOptions: false, includeModLock: true, cancellationToken);
            var existing = instance.Shared is { } link && link.Account == account && _packs.Any(pack => pack.Id == link.PackId) ? link.PackId : null;
            var members = _packs.FirstOrDefault(pack => pack.Id == existing)?.Members.Select(member => member.Uuid).ToList() ?? [];
            var (envelope, _) = await _sealed.Seal(await channelOf(account), await _recipes.Serialize(recipe), members, cancellationToken);
            var body = new { name = instance.Name, envelope, note = await _textHelper.Clean(note, 300) };
            var published = existing != null
                ? await _client.Send<SharedPackRevision>(HttpMethod.Put, $"/packs/{existing}", body, cancellationToken)
                : await _client.Send<SharedPackRevision>(HttpMethod.Post, "/packs", body, cancellationToken);
            if (published == null)
            {
                throw new AxoException("service.error");
            }

            instance = await _instances.Get(instanceId, cancellationToken);
            instance.Shared = new SharedInstanceLink
            {
                PackId = published.Id,
                Account = account,
                Owner = true,
                Revision = published.Revision,
                Items = [.. await _recipes.ItemKeys(recipe)],
                Fingerprint = await fingerprint(recipe)
            };
            await _instances.Save(instance, cancellationToken);
            await _social.SyncNow(cancellationToken);
        }

        public async Task Invite(string packId, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken)
        {
            if (recipients.Count is 0 or > 20)
            {
                throw new AxoException("inbox.noRecipients");
            }

            var added = recipients.Select(_uuidHelper.RequireUuid).ToArray();
            var content = await fetch(packId, cancellationToken);
            var members = _packs.FirstOrDefault(pack => pack.Id == content.Id)?.Members.Select(member => member.Uuid) ?? [];
            var (envelope, withoutKeys) = await _sealed.Seal(await channelOf(await requireAccount()), content.Payload!, [.. members.Concat(added).Distinct()],
                cancellationToken);
            if (withoutKeys.Intersect(added).ToList() is { Count: > 0 } missing)
            {
                var names = missing.Select(uuid => _social.Friends.FirstOrDefault(friend => friend.Uuid == uuid)?.Name ?? "?");
                throw new AxoException("inbox.noKeys", new() { ["names"] = string.Join(", ", names) });
            }

            await _client.Send(HttpMethod.Post, $"/packs/{_uuidHelper.RequireUuid(packId)}/members", new { recipients = added, envelope }, cancellationToken);
            await _social.SyncNow(cancellationToken);
        }

        public async Task RemoveMember(string packId, string uuid, CancellationToken cancellationToken)
        {
            var member = _uuidHelper.RequireUuid(uuid);
            await _client.Send(HttpMethod.Delete, $"/packs/{_uuidHelper.RequireUuid(packId)}/members/{member}", cancellationToken: cancellationToken);
            if (member == await requireAccount())
            {
                await unlink(packId, cancellationToken);
            }

            await _social.SyncNow(cancellationToken);
        }

        public async Task Unshare(string packId, CancellationToken cancellationToken)
        {
            await _client.Send(HttpMethod.Delete, $"/packs/{_uuidHelper.RequireUuid(packId)}", cancellationToken: cancellationToken);
            await unlink(packId, cancellationToken);
            await _social.SyncNow(cancellationToken);
        }

        public async Task<string> Subscribe(string packId, CancellationToken cancellationToken)
        {
            var account = await requireAccount();
            if ((await linkedInstances(cancellationToken)).TryGetValue(packId, out var known))
            {
                return known.Id;
            }

            var content = await fetch(packId, cancellationToken);
            var recipe = await _recipes.Parse(content.Payload!);
            var instanceId = await _jobs.Run("inbox.instance", new TextRef("inbox.installingInstance", ("name", await _textHelper.Clean(content.Name, 60))),
                async job =>
                {
                    var id = await _recipes.Create(recipe, job);
                    var instance = await _instances.Get(id, job.Token);
                    instance.Shared = await linkOf(content, recipe, account);
                    await _instances.Save(instance, job.Token);
                    return id;
                }, outer: cancellationToken);
            await _client.Send(HttpMethod.Post, $"/packs/{_uuidHelper.RequireUuid(packId)}/subscribe", new { }, cancellationToken);
            await reportInstalled(content, cancellationToken);
            await _social.SyncNow(cancellationToken);
            return instanceId;
        }

        public async Task Update(string packId, CancellationToken cancellationToken)
        {
            _failed.RemoveWhere(entry => entry.StartsWith(packId, StringComparison.Ordinal));
            if (!(await linkedInstances(cancellationToken)).TryGetValue(packId, out var instance))
            {
                throw new AxoException("errors.notFound");
            }

            await apply(instance.Id, packId, cancellationToken);
            await _social.SyncNow(cancellationToken);
        }

        public async Task EnsureCurrent(string instanceId, CancellationToken cancellationToken)
        {
            var instance = await _instances.Get(instanceId, cancellationToken);
            if (instance.Shared is not { Owner: false } link)
            {
                return;
            }

            try
            {
                await _updateLock.WaitAsync(cancellationToken);
                _updateLock.Release();
                if (_packs.FirstOrDefault(pack => pack.Id == link.PackId) is { } pack && await needsUpdate(pack, link) && !await _games.IsRunning(instanceId))
                {
                    await apply(instanceId, pack.Id, cancellationToken);
                }
            }
            catch (Exception exception) when (exception is AxoException or HttpRequestException or IOException)
            {
                _appLog.Warn("Geteilte Instanz vor dem Start aktualisieren", exception);
            }
        }

        private void onSynced(SyncResponse sync)
        {
            _ = handle();

            async Task handle()
            {
                if (sync.Packs == null)
                {
                    return;
                }

                await setPacks(sync.Packs);
                _ = updateAll();
            }
        }

        private Task onGameExited()
        {
            _ = updateAll();
            return Task.CompletedTask;
        }

        private Task setPacks(IReadOnlyList<SharedPack> packs)
        {
            _packs = packs;
            _events.Publish("packs.changed");
            return Task.CompletedTask;
        }

        private async Task updateAll()
        {
            try
            {
                var links = await linkedInstances(CancellationToken.None);
                foreach (var pack in _packs)
                {
                    if (!links.TryGetValue(pack.Id, out var instance) || !await needsUpdate(pack, instance.Shared!) || await _games.IsRunning(instance.Id))
                    {
                        continue;
                    }

                    var attempt = $"{pack.Id}:{pack.Revision}";
                    if (_failed.Contains(attempt))
                    {
                        continue;
                    }

                    try
                    {
                        await apply(instance.Id, pack.Id, CancellationToken.None);
                    }
                    catch (Exception exception) when (exception is AxoException or HttpRequestException or IOException or OperationCanceledException)
                    {
                        _failed.Add(attempt);
                        _appLog.Warn($"Geteilte Instanz {pack.Name} aktualisieren", exception);
                    }
                }
            }
            catch (Exception exception) when (exception is AxoException or IOException)
            {
                _appLog.Warn("Geteilte Instanzen prüfen", exception);
            }
        }

        private Task<bool> needsUpdate(SharedPack pack, SharedInstanceLink link) => Task.FromResult(!link.Owner && pack.Role == "subscribed" && link.Revision < pack.Revision);

        private async Task apply(string instanceId, string packId, CancellationToken cancellationToken)
        {
            await _updateLock.WaitAsync(cancellationToken);
            try
            {
                if (await _games.IsRunning(instanceId))
                {
                    throw new AxoException("instances.running");
                }

                var instance = await _instances.Get(instanceId, cancellationToken);
                if (instance.Shared is not { Owner: false } link)
                {
                    return;
                }

                var content = await fetch(packId, cancellationToken);
                if (content.Revision <= link.Revision)
                {
                    return;
                }

                var recipe = await _recipes.Parse(content.Payload!);
                await _jobs.Run("shared.update", new TextRef("packs.updating", ("name", instance.Name)), async job =>
                {
                    await _recipes.Apply(instanceId, recipe, link.Items, job);
                    var updated = await _instances.Get(instanceId, job.Token);
                    updated.Shared = await linkOf(content, recipe, link.Account);
                    await _instances.Save(updated, job.Token);
                }, instanceId, cancellationToken);
                await reportInstalled(content, cancellationToken);
                _events.Publish("instances.changed");
                _events.Publish("packs.changed");
                _events.Publish("content.changed", new { instanceId });
                _events.Publish("toast", new { text = new TextRef("packs.updated", ("name", instance.Name), ("owner", content.Owner.Name)) });
            }
            finally
            {
                _updateLock.Release();
            }
        }

        public Task<SharedPackContent> Content(string packId, CancellationToken cancellationToken) => fetch(packId, cancellationToken);

        private Task<string> channelOf(string owner) => Task.FromResult("pack:" + owner);

        private async Task<SharedPackContent> fetch(string packId, CancellationToken cancellationToken)
        {
            var content = await _client.Send<SharedPackContent>(HttpMethod.Get, $"/packs/{_uuidHelper.RequireUuid(packId)}", cancellationToken: cancellationToken)
                          ?? throw new AxoException("service.error");
            if (content.Envelope is not { ValueKind: System.Text.Json.JsonValueKind.Object } envelope)
            {
                return content.Payload != null ? content : throw new AxoException("packs.unreadable");
            }

            var opened = await _sealed.Open(envelope, await channelOf(content.Owner.Uuid), content.Owner.Uuid, cancellationToken);
            return opened.Security switch
            {
                ChatSecurity.Encrypted => content with { Payload = opened.Text },
                ChatSecurity.Unverified => throw new AxoException("inbox.unverified", new() { ["name"] = content.Owner.Name }),
                _ => throw new AxoException("packs.unreadable", new() { ["name"] = content.Owner.Name })
            };
        }

        private async Task reportInstalled(SharedPackContent content, CancellationToken cancellationToken)
        {
            try
            {
                await _client.Send(HttpMethod.Put, $"/packs/{content.Id}/installed", new { revision = content.Revision }, cancellationToken);
            }
            catch (AxoException exception)
            {
                await _appLog.Info($"Fassung melden: {exception.Message}");
            }
        }

        private async Task<SharedInstanceLink> linkOf(SharedPackContent content, InstanceRecipe recipe, string account) => new()
        {
            PackId = content.Id,
            Account = account,
            Revision = content.Revision,
            Items = [.. await _recipes.ItemKeys(recipe)]
        };

        private async Task unlink(string packId, CancellationToken cancellationToken)
        {
            if ((await linkedInstances(cancellationToken)).TryGetValue(packId, out var instance))
            {
                instance.Shared = null;
                await _instances.Save(instance, cancellationToken);
                _events.Publish("instances.changed");
            }
        }

        private async Task<Dictionary<string, Instance>> linkedInstances(CancellationToken cancellationToken)
        {
            var account = _social.Me?.Uuid;
            return (await _instances.LoadAll(cancellationToken))
                .Where(instance => instance.Shared != null && instance.Shared.Account == account)
                .GroupBy(instance => instance.Shared!.PackId)
                .ToDictionary(group => group.Key, group => group.First());
        }

        private Task<string> requireAccount() => Task.FromResult(_social.Me?.Uuid ?? throw new AxoException("service.notSignedIn"));

        private async Task<string> fingerprint(InstanceRecipe recipe) =>
            await _textHelper.Sha256Hex(Encoding.UTF8.GetBytes(await _recipes.Serialize(recipe)));
    }
}
