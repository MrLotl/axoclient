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
    /// <summary>
    /// Postfach: Instanzen (als Rezept), Mods, Server und Einladungen an Freunde senden und empfangen. Pakete enthalten
    /// nur IDs von Modrinth bzw. CurseForge; der Empfänger lädt selbst und prüft die Hashes. Nie Pfade, nie Java-Argumente.
    /// </summary>
    public sealed class InboxManager : IInboxManager
    {
        private readonly IOnlineClient _client;
        private readonly ISocialService _social;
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
        // Screenshots: verkleinertes JPEG als Base64; verschlüsselt passt das noch in ein Paket des Dienstes (1,1 Mio. Zeichen)
        private const int MaxScreenshotChars = 760_000;

        public InboxManager(
            IOnlineClient client,
            ISocialService social,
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

        public Task SendServer(string name, string address, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken) =>
            _serverPing.IsValidAddress(address)
                ? send("server", name, new RecipeServer(_textHelper.Clean(name, 80), address.Trim()), recipients, cancellationToken)
                : throw new AxoException("servers.addressInvalid");

        public Task SendInvite(string address, string? instanceName, string? minecraft, IReadOnlyCollection<string> recipients,
            CancellationToken cancellationToken) =>
            send("invite", address, new InvitePayload(address, instanceName, minecraft), recipients, cancellationToken);

        public Task SendScreenshot(string fileName, string imageBase64, DateTimeOffset takenAt, string? instanceName,
            IReadOnlyCollection<string> recipients, CancellationToken cancellationToken)
        {
            // Nur echte Bilder verschicken; was nicht passt, verkleinert die UI vorher
            readImage(imageBase64);
            var payload = new ScreenshotPayload(_textHelper.Clean(fileName, 100), imageBase64, takenAt,
                instanceName == null ? null : _textHelper.Clean(instanceName, 60));
            return send("screenshot", payload.File, payload, recipients, cancellationToken, MaxScreenshotChars);
        }

        private byte[] readImage(string base64)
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

            return _imageFormats.IsPngOrJpeg(image) ? image : throw new AxoException("inbox.invalid");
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
            var cleanTitle = _textHelper.Clean(title, 80);
            if (kind == "invite")
            {
                // Einladungen bleiben lesbar: die Adresse steht auch in der Benachrichtigung
                await _client.Send(HttpMethod.Post, "/inbox", new { recipients = uuids, kind, title = cleanTitle, payload = json }, cancellationToken);
                return;
            }

            var me = _social.Me?.Uuid ?? throw new AxoException("service.notSignedIn");
            var (envelope, withoutKeys) = await _sealed.Seal(channelOf(me, kind), json, uuids, cancellationToken);
            if (withoutKeys.Count > 0)
            {
                var names = withoutKeys.Select(uuid => _social.Friends.FirstOrDefault(friend => friend.Uuid == uuid)?.Name ?? "?");
                throw new AxoException("inbox.noKeys", new() { ["names"] = string.Join(", ", names) });
            }

            await _client.Send(HttpMethod.Post, "/inbox", new { recipients = uuids, kind, title = cleanTitle, envelope }, cancellationToken);
        }

        /// <summary>Bindet den Inhalt an Absender und Art: der Dienst kann ihn nicht unbemerkt umdeuten.</summary>
        private string channelOf(string sender, string kind) => $"inbox:{sender}:{kind}";

        public async Task<InboxContent> Fetch(string id, CancellationToken cancellationToken)
        {
            requireId(id);
            var item = await _client.Send<JsonElement>(HttpMethod.Get, $"/inbox/{id}", cancellationToken: cancellationToken);
            var kind = item.GetProperty("kind").GetString() ?? "";
            var sender = item.GetProperty("sender").Deserialize<InboxSender>(_jsonHelper.Options) ?? throw new AxoException("inbox.invalid");
            string payload;
            var security = ChatSecurity.Plain;
            if (item.TryGetProperty("envelope", out var envelope) && envelope.ValueKind == JsonValueKind.Object)
            {
                var opened = await _sealed.Open(envelope, channelOf(sender.Uuid, kind), sender.Uuid, cancellationToken);
                // Installiert wird nur, was der Absender nachweislich selbst verschickt hat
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
            await _client.Send(HttpMethod.Delete, $"/inbox/{requireId(id)}", cancellationToken: cancellationToken);
            await _social.SyncNow(cancellationToken);
        }

        /// <summary>Paket annehmen: Instanz anlegen, Mod installieren oder Server eintragen.</summary>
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
                        var recipe = _recipes.Parse(payloadText);
                        result = await _jobs.Run("inbox.instance", new TextRef("inbox.installingInstance", ("name", _textHelper.Clean(recipe.Name, 60))),
                            job => _recipes.Create(recipe, job));
                        break;
                    }
                case "mod":
                    {
                        var mod = JsonSerializer.Deserialize<RecipeContent>(payloadText, _jsonHelper.Options) ?? throw new AxoException("inbox.invalid");
                        var target = targetInstanceId ?? throw new AxoException("inbox.chooseInstance");
                        var type = _recipes.ParseType(mod.Type);
                        await _jobs.Run("content.install", new TextRef("content.installing"),
                            job => _content.Install(target, type, new InstallRequest(_recipes.RequireSource(mod.Source), mod.ProjectId, mod.VersionId), job),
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
                        var shot = ParseScreenshot(payloadText);
                        await _screenshots.SaveReceived(readImage(shot.Image), shot.File,
                            new ReceivedScreenshot(item.Sender.Uuid, item.Sender.Name, shot.TakenAt, shot.Instance), cancellationToken);
                        result = _screenshots.FriendsId;
                        break;
                    }
                case "invite":
                    // Einladungen werden in der UI über "Beitreten" angenommen
                    break;
                default:
                    throw new AxoException("inbox.invalid");
            }
            await Discard(id, cancellationToken);
            return result;
        }

        public ScreenshotPayload ParseScreenshot(string payload)
        {
            try
            {
                return JsonSerializer.Deserialize<ScreenshotPayload>(payload, _jsonHelper.Options) is { File: not null, Image: not null } shot
                    ? shot
                    : throw new AxoException("inbox.invalid");
            }
            catch (JsonException)
            {
                throw new AxoException("inbox.invalid");
            }
        }

        private string requireId(string id) =>
            id.Length is > 0 and <= 64 && id.All(character => char.IsAsciiLetterOrDigit(character) || character == '-') ? id : throw new AxoException("errors.invalidId");
    }
}
