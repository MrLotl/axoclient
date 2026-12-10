using System.Text.Json;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;
using AxoClient.Game.Contract;

namespace AxoClient.Content
{
    public sealed class ModrinthProvider : IContentProvider, IModrinthProvider
    {
        private readonly IApiClient _api;
        private readonly ITextHelper _textHelper;
        private readonly ILoaderNames _loaderNames;
        private readonly IUrlHelper _urlHelper;
        private const string Api = "https://api.modrinth.com/v2";
        private const int IdsPerRequest = 50;

        private readonly TimeSpan _searchCache = TimeSpan.FromMinutes(5);
        private readonly TimeSpan _versionCache = TimeSpan.FromHours(1);

        public ModrinthProvider(IApiClient api, ITextHelper textHelper, ILoaderNames loaderNames, IUrlHelper urlHelper)
        {
            _api = api;
            _textHelper = textHelper;
            _loaderNames = loaderNames;
            _urlHelper = urlHelper;
        }

        public string Source => "modrinth";
        public bool IsAvailable => true;

        public Task<string> ProjectType(ProjectKind kind) => Task.FromResult(kind switch
        {
            ProjectKind.Mod => "mod",
            ProjectKind.ResourcePack => "resourcepack",
            ProjectKind.ShaderPack => "shader",
            ProjectKind.DataPack => "datapack",
            _ => "modpack"
        });

        public async Task<SearchPage> Search(SearchQuery query, CancellationToken cancellationToken)
        {
            var projectType = await ProjectType(query.Kind);
            var facets = new List<string[]> { query.Kind == ProjectKind.DataPack ? ["categories:datapack"] : new[] { $"project_type:{projectType}" } };
            if (query.MinecraftVersion != null)
            {
                facets.Add([$"versions:{query.MinecraftVersion}"]);
            }

            if (query.Loader is { } loader && loader != LoaderType.Vanilla && query.Kind is ProjectKind.Mod or ProjectKind.Modpack)
            {
                facets.Add((await LoaderCategories(loader)).Select(category => $"categories:{category}").ToArray());
            }
            else if (query.Kind == ProjectKind.Modpack)
            {
                facets.Add(["categories:fabric", "categories:forge", "categories:neoforge", "categories:quilt"]);
            }

            var categories = query.Categories.Where(category => !string.IsNullOrWhiteSpace(category) && _textHelper.IsValidId(category)).Distinct().Take(20).ToArray();
            if (categories.Length > 0)
            {
                facets.Add(categories.Select(category => $"categories:{category}").ToArray());
            }

            var index = query.Sort switch
            {
                SearchSort.Newest => "newest",
                SearchSort.Updated => "updated",
                SearchSort.Relevance when !string.IsNullOrWhiteSpace(query.Text) => "relevance",
                _ => "downloads"
            };
            var pageSize = Math.Clamp(query.PageSize, 1, 100);
            var url = $"{Api}/search?limit={pageSize}&offset={Math.Max(0, query.Page) * pageSize}&index={index}" +
                      $"&query={Uri.EscapeDataString(await _textHelper.Clean(query.Text, 100))}" +
                      $"&facets={Uri.EscapeDataString(JsonSerializer.Serialize(facets))}";

            using var json = JsonDocument.Parse(await _api.GetString(url, _searchCache, cancellationToken));
            var items = await json.RootElement.GetProperty("hits").EnumerateArray().ToAsyncEnumerable().Select(async (JsonElement hit, CancellationToken _) =>
            {
                var categories = await strings(hit, "display_categories");
                if (categories.Count == 0)
                {
                    categories = await strings(hit, "categories");
                }

                var slug = hit.GetProperty("slug").GetString() ?? "";
                return new ContentProject(Source,
                    hit.GetProperty("project_id").GetString()!,
                    slug,
                    await _textHelper.Clean(hit.GetProperty("title").GetString(), 100),
                    await _textHelper.Clean(await readString(hit, "author"), 60),
                    await _textHelper.Clean(await readString(hit, "description"), 400),
                    await _urlHelper.SafeUrl(await readString(hit, "icon_url")),
                    await _urlHelper.SafeUrl(hit.TryGetProperty("featured_gallery", out var featuredGallery) && featuredGallery.ValueKind == JsonValueKind.String
                        ? featuredGallery.GetString()
                        : (await strings(hit, "gallery")).FirstOrDefault()),
                    hit.TryGetProperty("downloads", out var downloads) ? downloads.GetInt64() : 0,
                    await categories.ToAsyncEnumerable().Where(async (string category, CancellationToken _) => !await isLoaderCategory(category)).ToListAsync(),
                    await (await strings(hit, "categories")).ToAsyncEnumerable().Where(async (string item, CancellationToken _) => await isLoaderCategory(item)).ToListAsync(),
                    await strings(hit, "versions"),
                    hit.TryGetProperty("date_modified", out var dateModified) && dateModified.ValueKind == JsonValueKind.String ? dateModified.GetDateTimeOffset() : null,
                    $"https://modrinth.com/{projectType}/{Uri.EscapeDataString(slug)}");
            }).ToListAsync();
            return new SearchPage(items, json.RootElement.GetProperty("total_hits").GetInt32());
        }

        public async Task<ContentProject> GetProject(string id, CancellationToken cancellationToken)
        {
            using var json = JsonDocument.Parse(await _api.GetString($"{Api}/project/{Uri.EscapeDataString(id)}", _versionCache, cancellationToken));
            return await parseProject(json.RootElement);
        }

        public async Task<ProjectDetails> GetDetails(string id, CancellationToken cancellationToken)
        {
            using var json = JsonDocument.Parse(await _api.GetString($"{Api}/project/{Uri.EscapeDataString(id)}", _versionCache, cancellationToken));
            var root = json.RootElement;
            var project = (await parseProject(root)) with { Author = await owner(id, await readString(root, "organization"), cancellationToken) };

            var gallery = new List<ProjectImage>();
            if (root.TryGetProperty("gallery", out var galleryElement) && galleryElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var image in galleryElement.EnumerateArray()
                    .OrderByDescending(image => image.TryGetProperty("featured", out var featured) && featured.ValueKind == JsonValueKind.True)
                    .ThenBy(image => image.TryGetProperty("ordering", out var ordering) && ordering.ValueKind == JsonValueKind.Number ? ordering.GetInt64() : 0)
                    .Take(40))
                {
                    if (await _urlHelper.SafeUrl(await readString(image, "url")) is { } url)
                    {
                        gallery.Add(new ProjectImage(url, await nullIfEmpty(await _textHelper.Clean(await readString(image, "title"), 120)),
                            await nullIfEmpty(await _textHelper.Clean(await readString(image, "description"), 400))));
                    }
                }
            }

            var links = new List<ProjectLink>();
            foreach (var (kind, property) in new[] { ("source", "source_url"), ("issues", "issues_url"), ("wiki", "wiki_url"), ("discord", "discord_url") })
            {
                if (await _urlHelper.SafeUrl(await readString(root, property)) is { } url)
                {
                    links.Add(new ProjectLink(kind, url));
                }
            }
            if (root.TryGetProperty("donation_urls", out var donations) && donations.ValueKind == JsonValueKind.Array)
            {
                foreach (var donation in donations.EnumerateArray().Take(5))
                {
                    if (await _urlHelper.SafeUrl(await readString(donation, "url")) is { } url)
                    {
                        links.Add(new ProjectLink("donation", url, await nullIfEmpty(await _textHelper.Clean(await readString(donation, "platform"), 40))));
                    }
                }
            }

            string? license = null;
            if (root.TryGetProperty("license", out var licenseElement) && licenseElement.ValueKind == JsonValueKind.Object)
            {
                var licenseId = await readString(licenseElement, "id") ?? "";
                if (licenseId.StartsWith("LicenseRef-", StringComparison.Ordinal))
                {
                    licenseId = licenseId["LicenseRef-".Length..].Replace('-', ' ');
                }
                license = await nullIfEmpty(await _textHelper.Clean(await readString(licenseElement, "name"), 80)) ?? await nullIfEmpty(await _textHelper.Clean(licenseId, 80));
            }

            return new ProjectDetails(project, _textHelper.CleanMultiline(await readString(root, "body"), 300_000), false, gallery, links, license,
                root.TryGetProperty("followers", out var followers) && followers.ValueKind == JsonValueKind.Number ? followers.GetInt64() : 0,
                root.TryGetProperty("published", out var published) && published.ValueKind == JsonValueKind.String ? published.GetDateTimeOffset() : null,
                await readString(root, "client_side"), await readString(root, "server_side"));
        }

        private async Task<string> owner(string id, string? organizationId, CancellationToken cancellationToken)
        {
            if (organizationId != null)
            {
                try
                {
                    using var organization = JsonDocument.Parse(await _api.GetString(
                        $"https://api.modrinth.com/v3/organization/{Uri.EscapeDataString(organizationId)}", _versionCache, cancellationToken));
                    var name = await _textHelper.Clean(await readString(organization.RootElement, "name"), 60);
                    if (name.Length > 0)
                    {
                        return name;
                    }
                }
                catch (Exception exception) when (exception is AxoException or JsonException)
                {
                }
            }

            try
            {
                using var json = JsonDocument.Parse(await _api.GetString($"{Api}/project/{Uri.EscapeDataString(id)}/members", _versionCache, cancellationToken));
                if (json.RootElement.ValueKind != JsonValueKind.Array)
                {
                    return "";
                }

                var members = json.RootElement.EnumerateArray().ToList();
                var chosen = await members.ToAsyncEnumerable().FirstOrDefaultAsync(async (JsonElement member, CancellationToken _) => await readString(member, "role") == "Owner");
                if (chosen.ValueKind == JsonValueKind.Undefined && members.Count > 0)
                {
                    chosen = members[0];
                }

                return chosen.ValueKind == JsonValueKind.Object && chosen.TryGetProperty("user", out var user)
                    ? await _textHelper.Clean(await readString(user, "username"), 60)
                    : "";
            }
            catch (Exception exception) when (exception is AxoException or JsonException)
            {
                return "";
            }
        }

        private Task<string?> nullIfEmpty(string text) => Task.FromResult(text.Length == 0 ? null : text);

        public async Task<IReadOnlyDictionary<string, ContentProject>> GetProjects(IEnumerable<string> ids, CancellationToken cancellationToken)
        {
            var result = new Dictionary<string, ContentProject>();
            foreach (var chunk in ids.Distinct().Chunk(IdsPerRequest))
            {
                using var json = JsonDocument.Parse(await _api.GetString(
                    $"{Api}/projects?ids={Uri.EscapeDataString(JsonSerializer.Serialize(chunk))}", _versionCache, cancellationToken));
                foreach (var project in await json.RootElement.EnumerateArray().ToAsyncEnumerable().Select(async (JsonElement item, CancellationToken _) => await parseProject(item)).ToListAsync())
                {
                    result[project.Id] = project;
                }
            }
            return result;
        }

        public async Task<IReadOnlyDictionary<string, string>> ServerSides(IEnumerable<string> ids, CancellationToken cancellationToken)
        {
            var result = new Dictionary<string, string>();
            foreach (var chunk in ids.Distinct().Chunk(IdsPerRequest))
            {
                using var json = JsonDocument.Parse(await _api.GetString(
                    $"{Api}/projects?ids={Uri.EscapeDataString(JsonSerializer.Serialize(chunk))}", _versionCache, cancellationToken));
                foreach (var projectElement in json.RootElement.EnumerateArray())
                {
                    if (projectElement.TryGetProperty("id", out var id) && id.GetString() is { } key)
                    {
                        result[key] = await readString(projectElement, "server_side") ?? "unknown";
                    }
                }
            }
            return result;
        }

        private async Task<ContentProject> parseProject(JsonElement projectElement)
        {
            var type = await readString(projectElement, "project_type") ?? "mod";
            var slug = await readString(projectElement, "slug") ?? "";
            return new ContentProject(Source, projectElement.GetProperty("id").GetString()!, slug,
                await _textHelper.Clean(await readString(projectElement, "title"), 100), "", await _textHelper.Clean(await readString(projectElement, "description"), 400), await _urlHelper.SafeUrl(await readString(projectElement, "icon_url")),
                null, projectElement.TryGetProperty("downloads", out var downloads) ? downloads.GetInt64() : 0,
                await (await strings(projectElement, "categories")).ToAsyncEnumerable().Where(async (string category, CancellationToken _) => !await isLoaderCategory(category)).ToListAsync(),
                await strings(projectElement, "loaders"), await strings(projectElement, "game_versions"),
                projectElement.TryGetProperty("updated", out var updated) && updated.ValueKind == JsonValueKind.String ? updated.GetDateTimeOffset() : null,
                $"https://modrinth.com/{type}/{Uri.EscapeDataString(slug)}");
        }

        public async Task<IReadOnlyList<ContentVersion>> GetVersions(string projectId, string? minecraftVersion,
            LoaderType? loader, ProjectKind kind, CancellationToken cancellationToken)
        {
            var url = $"{Api}/project/{Uri.EscapeDataString(projectId)}/version?include_changelog=false";
            if (minecraftVersion != null)
            {
                url += $"&game_versions={Uri.EscapeDataString(JsonSerializer.Serialize(new[] { minecraftVersion }))}";
            }

            if (loader is { } loaderType && loaderType != LoaderType.Vanilla && kind is ProjectKind.Mod or ProjectKind.Modpack)
            {
                url += $"&loaders={Uri.EscapeDataString(JsonSerializer.Serialize(await LoaderCategories(loaderType)))}";
            }
            else if (kind == ProjectKind.DataPack)
            {
                url += $"&loaders={Uri.EscapeDataString("[\"datapack\"]")}";
            }
            else if (kind == ProjectKind.ShaderPack)
            {
                url += $"&loaders={Uri.EscapeDataString("[\"iris\",\"optifine\",\"canvas\",\"vanilla\"]")}";
            }

            using var json = JsonDocument.Parse(await _api.GetString(url, _versionCache, cancellationToken));
            return await json.RootElement.EnumerateArray().ToAsyncEnumerable().Select(async (JsonElement item, CancellationToken _) => await ParseVersion(item)).OrderByDescending(version => version.Published).ToListAsync();
        }

        public async Task<ContentVersion?> GetVersion(string versionId, CancellationToken cancellationToken)
        {
            try
            {
                using var json = JsonDocument.Parse(await _api.GetString($"{Api}/version/{Uri.EscapeDataString(versionId)}",
                    _versionCache, cancellationToken));
                return await ParseVersion(json.RootElement);
            }
            catch (AxoException exception) when (exception.Code == "errors.notFound")
            {
                return null;
            }
        }

        public async Task<IReadOnlyDictionary<string, ContentVersion>> GetVersionsByIds(IEnumerable<string> ids, CancellationToken cancellationToken)
        {
            var result = new Dictionary<string, ContentVersion>();
            foreach (var chunk in ids.Distinct().Chunk(IdsPerRequest))
            {
                using var json = JsonDocument.Parse(await _api.GetString(
                    $"{Api}/versions?ids={Uri.EscapeDataString(JsonSerializer.Serialize(chunk))}", _versionCache, cancellationToken));
                foreach (var version in await json.RootElement.EnumerateArray().ToAsyncEnumerable().Select(async (JsonElement item, CancellationToken _) => await ParseVersion(item)).ToListAsync())
                {
                    result[version.Id] = version;
                }
            }
            return result;
        }

        public async Task<IReadOnlyDictionary<string, ContentVersion>> Identify(IReadOnlyCollection<LocalFileHash> files,
            CancellationToken cancellationToken)
        {
            var hashes = files.Select(file => file.Sha1).Distinct().ToList();
            if (hashes.Count == 0)
            {
                return new Dictionary<string, ContentVersion>();
            }

            var result = new Dictionary<string, ContentVersion>();
            foreach (var chunk in hashes.Chunk(500))
            {
                var response = await _api.PostJson<Dictionary<string, JsonElement>>($"{Api}/version_files",
                    new { hashes = chunk, algorithm = "sha1" }, cancellationToken);
                foreach (var (hash, version) in response ?? [])
                {
                    result[hash] = await ParseVersion(version);
                }
            }
            return result;
        }

        public async Task<IReadOnlyDictionary<string, ContentVersion>> LatestForHashes(IReadOnlyCollection<string> sha1,
            string minecraftVersion, LoaderType? loader, ProjectKind kind, CancellationToken cancellationToken)
        {
            if (sha1.Count == 0)
            {
                return new Dictionary<string, ContentVersion>();
            }

            var loaders = loader is { } loaderType && loaderType != LoaderType.Vanilla && kind == ProjectKind.Mod
                ? await LoaderCategories(loaderType)
                : kind == ProjectKind.ShaderPack ? ["iris", "optifine"] : kind == ProjectKind.ResourcePack ? ["minecraft"] : [];
            var result = new Dictionary<string, ContentVersion>();
            foreach (var chunk in sha1.Distinct().Chunk(500))
            {
                object body = loaders.Length > 0
                    ? new { hashes = chunk, algorithm = "sha1", loaders, game_versions = new[] { minecraftVersion } }
                    : new { hashes = chunk, algorithm = "sha1", game_versions = new[] { minecraftVersion } };
                var response = await _api.PostJson<Dictionary<string, JsonElement>>($"{Api}/version_files/update", body, cancellationToken);
                foreach (var (hash, version) in response ?? [])
                {
                    result[hash] = await ParseVersion(version);
                }
            }
            return result;
        }

        internal async Task<ContentVersion> ParseVersion(JsonElement versionElement)
        {
            var files = versionElement.GetProperty("files").EnumerateArray().Select(file =>
            {
                var hashes = file.GetProperty("hashes");
                return new ContentFile(file.GetProperty("url").GetString()!, file.GetProperty("filename").GetString()!,
                    hashes.TryGetProperty("sha1", out var sha1) ? sha1.GetString() : null,
                    hashes.TryGetProperty("sha512", out var sha512) ? sha512.GetString() : null,
                    file.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number ? size.GetInt64() : 0,
                    file.TryGetProperty("primary", out var primary) && primary.GetBoolean());
            }).ToList();

            var otherDependencies = versionElement.TryGetProperty("dependencies", out var dependencies)
                ? await dependencies.EnumerateArray().ToAsyncEnumerable().Select(async (JsonElement dependency, CancellationToken _) => new ContentDependency(
                    await readString(dependency, "project_id"), await readString(dependency, "version_id"),
                    (await readString(dependency, "dependency_type")) switch
                    {
                        "required" => DependencyKind.Required,
                        "incompatible" => DependencyKind.Incompatible,
                        "embedded" => DependencyKind.Embedded,
                        _ => DependencyKind.Optional
                    })).ToListAsync()
                : [];

            return new ContentVersion(Source, versionElement.GetProperty("id").GetString()!, versionElement.GetProperty("project_id").GetString()!,
                await _textHelper.Clean(await readString(versionElement, "name"), 120), await _textHelper.Clean(await readString(versionElement, "version_number"), 80), await readString(versionElement, "version_type") ?? "release",
                versionElement.GetProperty("date_published").GetDateTimeOffset(), await strings(versionElement, "game_versions"),
                (await strings(versionElement, "loaders")).Select(loader => loader.ToLowerInvariant()).ToList(), files, otherDependencies,
                _textHelper.CleanMultiline(await readString(versionElement, "changelog"), 20_000) is { Length: > 0 } changelog ? changelog : null);
        }

        public async Task<string[]> LoaderCategories(LoaderType loader) => loader switch
        {
            LoaderType.Quilt => ["quilt", "fabric"],
            _ => [await _loaderNames.ModrinthId(loader)]
        };

        private Task<bool> isLoaderCategory(string category) =>
            Task.FromResult(category is "fabric" or "forge" or "neoforge" or "quilt" or "liteloader" or "modloader" or "rift" or "iris" or "optifine"
                or "canvas" or "vanilla" or "minecraft" or "bukkit" or "paper" or "spigot" or "velocity" or "datapack");

        private Task<string?> readString(JsonElement element, string name) =>
            Task.FromResult(element.TryGetProperty(name, out var valueElement) && valueElement.ValueKind == JsonValueKind.String ? valueElement.GetString() : null);

        private Task<List<string>> strings(JsonElement element, string name) =>
            Task.FromResult(element.TryGetProperty(name, out var arrayElement) && arrayElement.ValueKind == JsonValueKind.Array
                ? arrayElement.EnumerateArray().Where(arrayItem => arrayItem.ValueKind == JsonValueKind.String).Select(arrayItem => arrayItem.GetString()!).ToList()
                : []);
    }
}
