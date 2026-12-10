using System.Text.Json;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Instances;
using AxoClient.DataModel.Social;
using AxoClient.Instances.Contract;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    public sealed class InboxManager : IInboxManager
    {
        private readonly IOnlineClient _client;
        private readonly ISocialManager _social;
        private readonly IInstanceRecipes _recipes;
        private readonly IContentManager _content;
        private readonly IServerListManager _servers;
        private readonly IJobManager _jobs;
        private readonly ITextHelper _textHelper;
        private readonly IJsonHelper _jsonHelper;
        private readonly IServerPing _serverPing;
        private readonly IUuidHelper _uuidHelper;
        private readonly ISealedContent _sealed;
        private readonly IScreenshotManager _screenshots;
        private readonly IImageFormats _imageFormats;
        private const int MaxPayloadChars = 250_000;
        private const int MaxScreenshotChars = 760_000;

        public InboxManager(
            IOnlineClient client,
            ISocialManager social,
            IInstanceRecipes recipes,
            IContentManager content,
            IServerListManager servers,
            IJobManager jobs,
            ITextHelper textHelper,
            IJsonHelper jsonHelper,
            IServerPing serverPing,
            IUuidHelper uuidHelper,
            ISealedContent sealedContent,
            IScreenshotManager screenshots,
            IImageFormats imageFormats)
        {
            _screenshots = screenshots;
            _imageFormats = imageFormats;
            _sealed = sealedContent;
            _client = client;
            _social = social;
            _recipes = recipes;
            _content = content;
            _servers = servers;
            _jobs = jobs;
            _textHelper = textHelper;
            _jsonHelper = jsonHelper;
            _serverPing = serverPing;
            _uuidHelper = uuidHelper;
        }

        public async Task SendInstance(string instanceId, IReadOnlyCollection<string> recipients, bool includeServers, bool includeOptions,
            bool includeModLock, CancellationToken cancellationToken)
        {
            var recipe = await _recipes.Build(instanceId, includeServers, includeOptions, includeModLock, cancellationToken);
            await send("instance", recipe.Name, recipe, recipients, cancellationToken);
        }

        public Task SendMod(string title, RecipeContent mod, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken) =>
            send("mod", title, mod, recipients, cancellationToken);

        public async Task SendServer(string name, string address, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken) =>
            await (await _serverPing.IsValidAddress(address)
                ? send("server", name, new RecipeServer(await _textHelper.Clean(name, 80), address.Trim()), recipients, cancellationToken)
                : throw new AxoException("servers.addressInvalid"));

        public Task SendInvite(string address, string? instanceName, string? minecraft, IReadOnlyCollection<string> recipients,
            CancellationToken cancellationToken) =>
            send("invite", address, new InvitePayload(address, instanceName, minecraft), recipients, cancellationToken);

        public async Task SendScreenshot(string fileName, string imageBase64, DateTimeOffset takenAt, string? instanceName,
            IReadOnlyCollection<string> recipients, CancellationToken cancellationToken)
        {
            await readImage(imageBase64);
            var payload = new ScreenshotPayload(await _textHelper.Clean(fileName, 100), imageBase64, takenAt,
                instanceName == null ? null : await _textHelper.Clean(instanceName, 60));
            {
                await send("screenshot", payload.File, payload, recipients, cancellationToken, MaxScreenshotChars);
                return;
            }
        }

        private async Task<byte[]> readImage(string base64)
        {
            byte[] image;
            try
            {
                image = base64.Length <= MaxScreenshotChars ? Convert.FromBase64String(base64) : throw new AxoException("inbox.tooLarge");
            }
            catch (FormatException)
            {
                throw new AxoException("inbox.invalid");
            }

            return await _imageFormats.IsPngOrJpeg(image) ? image : throw new AxoException("inbox.invalid");
        }

        private async Task send(string kind, string title, object payload, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken,
            int maxChars = MaxPayloadChars)
        {
            var json = JsonSerializer.Serialize(payload, _jsonHelper.Compact);
            if (json.Length > maxChars)
            {
                throw new AxoException("inbox.tooLarge");
            }

            if (recipients.Count is 0 or > 20)
            {
                throw new AxoException("inbox.noRecipients");
            }

            var uuids = recipients.Select(_uuidHelper.RequireUuid).ToArray();
            var cleanTitle = await _textHelper.Clean(title, 80);
            if (kind == "invite")
            {
                await _client.Send(HttpMethod.Post, "/inbox", new { recipients = uuids, kind, title = cleanTitle, payload = json }, cancellationToken);
                return;
            }

            var me = _social.Me?.Uuid ?? throw new AxoException("service.notSignedIn");
            var (envelope, withoutKeys) = await _sealed.Seal(await channelOf(me, kind), json, uuids, cancellationToken);
            if (withoutKeys.Count > 0)
            {
                var names = withoutKeys.Select(uuid => _social.Friends.FirstOrDefault(friend => friend.Uuid == uuid)?.Name ?? "?");
                throw new AxoException("inbox.noKeys", new() { ["names"] = string.Join(", ", names) });
            }

            await _client.Send(HttpMethod.Post, "/inbox", new { recipients = uuids, kind, title = cleanTitle, envelope }, cancellationToken);
        }

        private Task<string> channelOf(string sender, string kind) => Task.FromResult($"inbox:{sender}:{kind}");

        public async Task<InboxContent> Fetch(string id, CancellationToken cancellationToken)
        {
            await requireId(id);
            var item = await _client.Send<JsonElement>(HttpMethod.Get, $"/inbox/{id}", cancellationToken: cancellationToken);
            var kind = item.GetProperty("kind").GetString() ?? "";
            var sender = item.GetProperty("sender").Deserialize<InboxSender>(_jsonHelper.Options) ?? throw new AxoException("inbox.invalid");
            string payload;
            var security = ChatSecurity.Plain;
            if (item.TryGetProperty("envelope", out var envelope) && envelope.ValueKind == JsonValueKind.Object)
            {
                var opened = await _sealed.Open(envelope, await channelOf(sender.Uuid, kind), sender.Uuid, cancellationToken);
                payload = opened.Security switch
                {
                    ChatSecurity.Encrypted => opened.Text!,
                    ChatSecurity.Unverified => throw new AxoException("inbox.unverified", new() { ["name"] = sender.Name }),
                    _ => throw new AxoException("inbox.unreadable")
                };
                security = opened.Security;
            }
            else
            {
                payload = item.TryGetProperty("payload", out var plain) ? plain.GetString() ?? "{}" : "{}";
            }

            return new InboxContent(item.GetProperty("id").GetString() ?? id, kind, item.GetProperty("title").GetString() ?? "", sender,
                item.GetProperty("created").GetInt64(), item.GetProperty("expires").GetInt64(), payload, security);
        }

        public async Task Discard(string id, CancellationToken cancellationToken)
        {
            await _client.Send(HttpMethod.Delete, $"/inbox/{await requireId(id)}", cancellationToken: cancellationToken);
            await _social.SyncNow(cancellationToken);
        }

        public async Task<string?> Accept(string id, string? targetInstanceId, CancellationToken cancellationToken)
        {
            var item = await Fetch(id, cancellationToken);
            var kind = item.Kind;
            var payloadText = item.Payload;
            if (payloadText.Length > (kind == "screenshot" ? MaxScreenshotChars + 1000 : MaxPayloadChars))
            {
                throw new AxoException("inbox.tooLarge");
            }

            string? result = null;
            switch (kind)
            {
                case "instance":
                    {
                        var recipe = await _recipes.Parse(payloadText);
                        result = await _jobs.Run("inbox.instance", new TextRef("inbox.installingInstance", ("name", await _textHelper.Clean(recipe.Name, 60))),
                            job => _recipes.Create(recipe, job));
                        break;
                    }
                case "mod":
                    {
                        var mod = JsonSerializer.Deserialize<RecipeContent>(payloadText, _jsonHelper.Options) ?? throw new AxoException("inbox.invalid");
                        var target = targetInstanceId ?? throw new AxoException("inbox.chooseInstance");
                        var type = await _recipes.ParseType(mod.Type);
                        await _jobs.Run("content.install", new TextRef("content.installing"),
                            async job => await _content.Install(target, type, new InstallRequest(await _recipes.RequireSource(mod.Source), mod.ProjectId, mod.VersionId), job),
                            target, cancellationToken);
                        result = target;
                        break;
                    }
                case "server":
                    {
                        var server = JsonSerializer.Deserialize<RecipeServer>(payloadText, _jsonHelper.Options) ?? throw new AxoException("inbox.invalid");
                        var target = targetInstanceId ?? throw new AxoException("inbox.chooseInstance");
                        await _servers.Add(target, server.Name, server.Address, 0);
                        result = target;
                        break;
                    }
                case "screenshot":
                    {
                        var shot = await ParseScreenshot(payloadText);
                        await _screenshots.SaveReceived(await readImage(shot.Image), shot.File,
                            new ReceivedScreenshot(item.Sender.Uuid, item.Sender.Name, shot.TakenAt, shot.Instance), cancellationToken);
                        result = _screenshots.FriendsId;
                        break;
                    }
                case "invite":
                    break;
                default:
                    throw new AxoException("inbox.invalid");
            }
            await Discard(id, cancellationToken);
            return result;
        }

        public Task<ScreenshotPayload> ParseScreenshot(string payload)
        {
            try
            {
                return Task.FromResult(JsonSerializer.Deserialize<ScreenshotPayload>(payload, _jsonHelper.Options) is { File: not null, Image: not null } shot
                    ? shot
                    : throw new AxoException("inbox.invalid"));
            }
            catch (JsonException)
            {
                throw new AxoException("inbox.invalid");
            }
        }

        private Task<string> requireId(string id) =>
            Task.FromResult(id.Length is > 0 and <= 64 && id.All(character => char.IsAsciiLetterOrDigit(character) || character == '-') ? id : throw new AxoException("errors.invalidId"));
    }
}
