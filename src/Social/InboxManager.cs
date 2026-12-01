using System.Text.Json;
using AxoClient.Accounts.Contract;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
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
        private const int MaxPayloadChars = 250_000;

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
            IUuidHelper uuidHelper)
        {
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

        private async Task send(string kind, string title, object payload, IReadOnlyCollection<string> recipients, CancellationToken cancellationToken)
        {
            var json = JsonSerializer.Serialize(payload, _jsonHelper.Compact);
            if (json.Length > MaxPayloadChars)
            {
                throw new AxoException("inbox.tooLarge");
            }

            if (recipients.Count is 0 or > 20)
            {
                throw new AxoException("inbox.noRecipients");
            }

            await _client.Send(HttpMethod.Post, "/inbox", new
            {
                recipients = recipients.Select(_uuidHelper.RequireUuid).ToArray(),
                kind,
                title = _textHelper.Clean(title, 80),
                payload = json
            }, cancellationToken);
        }

        public async Task<JsonElement> Fetch(string id, CancellationToken cancellationToken)
        {
            requireId(id);
            var item = await _client.Send<JsonElement>(HttpMethod.Get, $"/inbox/{id}", cancellationToken: cancellationToken);
            return item;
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
            var kind = item.GetProperty("kind").GetString();
            var payloadText = item.GetProperty("payload").GetString() ?? "{}";
            if (payloadText.Length > MaxPayloadChars)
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
                case "invite":
                    // Einladungen werden in der UI über "Beitreten" angenommen
                    break;
                default:
                    throw new AxoException("inbox.invalid");
            }
            await Discard(id, cancellationToken);
            return result;
        }

        private string requireId(string id) =>
            id.Length is > 0 and <= 64 && id.All(character => char.IsAsciiLetterOrDigit(character) || character == '-') ? id : throw new AxoException("errors.invalidId");
    }
}
