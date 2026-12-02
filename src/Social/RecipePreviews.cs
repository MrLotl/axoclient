using System.Text.Json;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Social;
using AxoClient.Social.Contract;

namespace AxoClient.Social
{
    /// <summary>
    /// Baut aus einem entschlüsselten Rezept eine Vorschau. Namen und Bilder kommen von Modrinth bzw. CurseForge; ist eine
    /// Quelle nicht erreichbar, steht dort die ID und der Eintrag gilt als unbekannt.
    /// </summary>
    public sealed class RecipePreviews : IRecipePreviews
    {
        private readonly IInboxManager _inbox;
        private readonly ISharedInstanceManager _packs;
        private readonly IInstanceRecipes _recipes;
        private readonly IContentProviders _providers;
        private readonly IJsonHelper _jsonHelper;
        private readonly IAppLog _appLog;

        public RecipePreviews(IInboxManager inbox, ISharedInstanceManager packs, IInstanceRecipes recipes, IContentProviders providers,
            IJsonHelper jsonHelper, IAppLog appLog)
        {
            _inbox = inbox;
            _packs = packs;
            _recipes = recipes;
            _providers = providers;
            _jsonHelper = jsonHelper;
            _appLog = appLog;
        }

        public async Task<RecipePreview> Inbox(string id, CancellationToken cancellationToken)
        {
            var item = await _inbox.Fetch(id, cancellationToken);
            switch (item.Kind)
            {
                case "instance":
                    return await fromRecipe("instance", item.Title, item.Sender, item.Security, _recipes.Parse(item.Payload), null, cancellationToken);
                case "mod":
                    {
                        var mod = JsonSerializer.Deserialize<RecipeContent>(item.Payload, _jsonHelper.Options) ?? throw new AxoException("inbox.invalid");
                        return new RecipePreview("mod", item.Title, item.Sender, item.Security, null, null, null,
                            await named([mod], cancellationToken), [], false, null, null);
                    }
                case "server":
                    {
                        var server = JsonSerializer.Deserialize<RecipeServer>(item.Payload, _jsonHelper.Options) ?? throw new AxoException("inbox.invalid");
                        return new RecipePreview("server", item.Title, item.Sender, item.Security, null, null, null, [], [server], false, null, null);
                    }
                case "screenshot":
                    {
                        var shot = _inbox.ParseScreenshot(item.Payload);
                        var mime = shot.Image.StartsWith("iVBOR", StringComparison.Ordinal) ? "image/png" : "image/jpeg";
                        return new RecipePreview("screenshot", item.Title, item.Sender, item.Security, null, null, null, [], [], false, null,
                            shot.Instance, $"data:{mime};base64,{shot.Image}");
                    }
                default:
                    throw new AxoException("inbox.invalid");
            }
        }

        public async Task<RecipePreview> Pack(string packId, CancellationToken cancellationToken)
        {
            var content = await _packs.Content(packId, cancellationToken);
            return await fromRecipe("pack", content.Name, content.Owner, ChatSecurity.Encrypted, _recipes.Parse(content.Payload!), content.Note,
                cancellationToken);
        }

        private async Task<RecipePreview> fromRecipe(string kind, string title, InboxSender sender, ChatSecurity security, InstanceRecipe recipe,
            string? note, CancellationToken cancellationToken) =>
            new(kind, title, sender, security, recipe.Minecraft, recipe.Loader, recipe.LoaderVersion, await named(recipe.Content, cancellationToken),
                recipe.Servers, !string.IsNullOrEmpty(recipe.Options), recipe.ModLock, note);

        private async Task<IReadOnlyList<RecipePreviewItem>> named(IReadOnlyCollection<RecipeContent> content, CancellationToken cancellationToken)
        {
            var projects = new Dictionary<string, ContentProject>();
            foreach (var group in content.GroupBy(item => item.Source))
            {
                try
                {
                    var found = await _providers.Get(group.Key).GetProjects(group.Select(item => item.ProjectId).Distinct(), cancellationToken);
                    foreach (var (id, project) in found)
                    {
                        projects[group.Key + ":" + id] = project;
                    }
                }
                catch (Exception exception) when (exception is AxoException or HttpRequestException or ArgumentException)
                {
                    _appLog.Info($"Vorschau: Namen von {group.Key} nicht abrufbar: {exception.Message}");
                }
            }

            return content
                .Select(item => projects.TryGetValue(item.Source + ":" + item.ProjectId, out var project)
                    ? new RecipePreviewItem(item.Type, item.Source, item.ProjectId, item.VersionId, project.Title, project.IconUrl, project.WebUrl, item.Pack, true)
                    : new RecipePreviewItem(item.Type, item.Source, item.ProjectId, item.VersionId, item.ProjectId, null, null, item.Pack, false))
                .OrderBy(item => item.Type)
                .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
