using System.Text.Json;
using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Game;

namespace AxoClient.Content
{
    public sealed class CurseForgeProvider : IContentProvider
    {
        private readonly IApiClient _api;
        private readonly string _serviceUrl;
        private readonly bool _enabled;
        private readonly ITextHelper _textHelper;
        private readonly IUrlHelper _urlHelper;
        private const int GameId = 432;
        private readonly TimeSpan _searchCache = TimeSpan.FromMinutes(5);
        private readonly TimeSpan _versionCache = TimeSpan.FromHours(1);

        public CurseForgeProvider(IApiClient api, string serviceUrl, bool enabled, ITextHelper textHelper, IUrlHelper urlHelper)
        {
            _api = api;
            _serviceUrl = serviceUrl;
            _enabled = enabled;
            _textHelper = textHelper;
            _urlHelper = urlHelper;
        }

        private string Base => _serviceUrl + "/v1/cf";

        public string Source => "curseforge";
        public bool IsAvailable => _enabled;

        private Task<int> classId(ProjectKind kind) => Task.FromResult(kind switch
        {
            ProjectKind.Mod => 6,
            ProjectKind.ResourcePack => 12,
            ProjectKind.ShaderPack => 6552,
            ProjectKind.DataPack => 6945,
            _ => 4471
        });

        private Task<int?> loaderId(LoaderType? loader) => Task.FromResult<int?>(loader switch
        {
            LoaderType.Forge => 1,
            LoaderType.Fabric => 4,
            LoaderType.Quilt => 5,
            LoaderType.NeoForge => 6,
            _ => null
        });

        private Task<string> loaderName(int id) => Task.FromResult(id switch
        {
            1 => "forge",
            4 => "fabric",
            5 => "quilt",
            6 => "neoforge",
            _ => ""
        });

        public async Task<SearchPage> Search(SearchQuery query, CancellationToken cancellationToken)
        {
            var pageSize = Math.Clamp(query.PageSize, 1, 50);
            var sort = query.Sort switch
            {
                SearchSort.Newest => 11,
                SearchSort.Updated => 3,
                SearchSort.Relevance => 1,
                _ => 6
            };
            var url = $"{Base}/mods/search?gameId={GameId}&classId={await classId(query.Kind)}&pageSize={pageSize}" +
                      $"&index={Math.Max(0, query.Page) * pageSize}&sortField={sort}&sortOrder=desc" +
                      $"&searchFilter={Uri.EscapeDataString(await _textHelper.Clean(query.Text, 100))}";
            if (query.MinecraftVersion != null)
            {
                url += $"&gameVersion={Uri.EscapeDataString(query.MinecraftVersion)}";
            }

            if (query.Kind is ProjectKind.Mod or ProjectKind.Modpack && await loaderId(query.Loader) is { } loader)
            {
                url += $"&modLoaderType={loader}";
            }

            using var json = JsonDocument.Parse(await _api.GetString(url, _searchCache, cancellationToken));
            var items = await json.RootElement.GetProperty("data").EnumerateArray().ToAsyncEnumerable().Select(async (JsonElement item, CancellationToken _) => await parseProject(item)).ToListAsync();
            var total = json.RootElement.TryGetProperty("pagination", out var pagination) ? Math.Min(pagination.GetProperty("totalCount").GetInt32(), 10_000) : items.Count;
            return new SearchPage(items, total);
        }

        public async Task<ContentProject> GetProject(string id, CancellationToken cancellationToken)
        {
            using var json = JsonDocument.Parse(await _api.GetString($"{Base}/mods/{await requireNumeric(id)}", _versionCache, cancellationToken));
            return await parseProject(json.RootElement.GetProperty("data"));
        }

        public async Task<ProjectDetails> GetDetails(string id, CancellationToken cancellationToken)
        {
            var numeric = await requireNumeric(id);
            using var json = JsonDocument.Parse(await _api.GetString($"{Base}/mods/{numeric}", _versionCache, cancellationToken));
            var mod = json.RootElement.GetProperty("data");
            var project = await parseProject(mod);

            var body = project.Description;
            var bodyIsHtml = false;
            try
            {
                using var description = JsonDocument.Parse(await _api.GetString($"{Base}/mods/{numeric}/description", _versionCache, cancellationToken));
                if (description.RootElement.TryGetProperty("data", out var html) && html.ValueKind == JsonValueKind.String)
                {
                    body = _textHelper.CleanMultiline(html.GetString(), 300_000);
                    bodyIsHtml = true;
                }
            }
            catch (Exception exception) when (exception is AxoException or JsonException)
            {
            }

            var gallery = new List<ProjectImage>();
            if (mod.TryGetProperty("screenshots", out var screenshots) && screenshots.ValueKind == JsonValueKind.Array)
            {
                foreach (var screenshot in screenshots.EnumerateArray().Take(40))
                {
                    var url = screenshot.TryGetProperty("url", out var urlElement) ? await _urlHelper.SafeUrl(urlElement.GetString()) : null;
                    if (url != null)
                    {
                        gallery.Add(new ProjectImage(url, await nullIfEmpty(await _textHelper.Clean(await text(screenshot, "title"), 120)),
                            await nullIfEmpty(await _textHelper.Clean(await text(screenshot, "description"), 400))));
                    }
                }
            }

            var links = new List<ProjectLink>();
            if (mod.TryGetProperty("links", out var linksElement) && linksElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var (kind, property) in new[] { ("website", "websiteUrl"), ("source", "sourceUrl"), ("issues", "issuesUrl"), ("wiki", "wikiUrl") })
                {
                    if (await _urlHelper.SafeUrl(await text(linksElement, property)) is { } url)
                    {
                        links.Add(new ProjectLink(kind, url));
                    }
                }
            }

            return new ProjectDetails(project, body, bodyIsHtml, gallery, links, null,
                mod.TryGetProperty("thumbsUpCount", out var thumbs) && thumbs.ValueKind == JsonValueKind.Number ? thumbs.GetInt64() : 0,
                mod.TryGetProperty("dateCreated", out var created) && created.ValueKind == JsonValueKind.String ? created.GetDateTimeOffset() : null,
                null, null);
        }

        private Task<string?> text(JsonElement element, string name) =>
            Task.FromResult(element.TryGetProperty(name, out var valueElement) && valueElement.ValueKind == JsonValueKind.String ? valueElement.GetString() : null);

        private Task<string?> nullIfEmpty(string value) => Task.FromResult(value.Length == 0 ? null : value);

        public async Task<IReadOnlyDictionary<string, ContentProject>> GetProjects(IEnumerable<string> ids, CancellationToken cancellationToken)
        {
            var numeric = await ids.Distinct().ToAsyncEnumerable().Select(async (string item, CancellationToken _) => await requireNumeric(item)).ToListAsync();
            if (numeric.Count == 0)
            {
                return new Dictionary<string, ContentProject>();
            }

            var response = await _api.PostJson<JsonElement>($"{Base}/mods", new { modIds = numeric }, cancellationToken);
            return await response.GetProperty("data").EnumerateArray().ToAsyncEnumerable().Select(async (JsonElement item, CancellationToken _) => await parseProject(item)).ToDictionaryAsync(contentProject => contentProject.Id);
        }

        public async Task<IReadOnlyList<ContentVersion>> GetVersions(string projectId, string? minecraftVersion,
            LoaderType? loader, ProjectKind kind, CancellationToken cancellationToken)
        {
            var url = $"{Base}/mods/{await requireNumeric(projectId)}/files?pageSize=50";
            if (minecraftVersion != null)
            {
                url += $"&gameVersion={Uri.EscapeDataString(minecraftVersion)}";
            }

            if (kind == ProjectKind.Mod && await loaderId(loader) is { } loaderTypeId)
            {
                url += $"&modLoaderType={loaderTypeId}";
            }

            using var json = JsonDocument.Parse(await _api.GetString(url, _versionCache, cancellationToken));
            return await json.RootElement.GetProperty("data").EnumerateArray().ToAsyncEnumerable().Select(async (JsonElement item, CancellationToken _) => await parseFile(item)).OrderByDescending(version => version.Published).ToListAsync();
        }

        public async Task<ContentVersion?> GetVersion(string versionId, CancellationToken cancellationToken)
        {
            var parts = versionId.Split(':');
            if (parts.Length != 2)
            {
                return null;
            }

            using var json = JsonDocument.Parse(await _api.GetString(
                $"{Base}/mods/{await requireNumeric(parts[0])}/files/{await requireNumeric(parts[1])}", _versionCache, cancellationToken));
            return await parseFile(json.RootElement.GetProperty("data"));
        }

        public async Task<IReadOnlyDictionary<string, ContentVersion>> Identify(IReadOnlyCollection<LocalFileHash> files,
            CancellationToken cancellationToken)
        {
            var withPrint = files.Where(file => file.Fingerprint != null).ToList();
            if (withPrint.Count == 0)
            {
                return new Dictionary<string, ContentVersion>();
            }

            var response = await _api.PostJson<JsonElement>($"{Base}/fingerprints/{GameId}",
                new { fingerprints = withPrint.Select(hash => hash.Fingerprint!.Value).ToArray() }, cancellationToken);
            var byPrint = withPrint.ToDictionary(hash => hash.Fingerprint!.Value, hash => hash.Sha1);
            var result = new Dictionary<string, ContentVersion>();
            foreach (var match in response.GetProperty("data").GetProperty("exactMatches").EnumerateArray())
            {
                var file = match.GetProperty("file");
                var print = file.GetProperty("fileFingerprint").GetUInt32();
                if (byPrint.TryGetValue(print, out var sha1))
                {
                    result[sha1] = await parseFile(file);
                }
            }
            return result;
        }

        private async Task<ContentProject> parseProject(JsonElement modElement)
        {
            var id = modElement.GetProperty("id").GetInt32().ToString();
            var slug = modElement.TryGetProperty("slug", out var slugElement) ? slugElement.GetString() ?? "" : "";
            var links = modElement.TryGetProperty("links", out var linksElement) ? linksElement : default;
            var logo = modElement.TryGetProperty("logo", out var logoElement) && logoElement.ValueKind == JsonValueKind.Object ? logoElement.GetProperty("thumbnailUrl").GetString() : null;
            var screenshots = modElement.TryGetProperty("screenshots", out var screenshotsElement) && screenshotsElement.ValueKind == JsonValueKind.Array && screenshotsElement.GetArrayLength() > 0
                ? screenshotsElement[0].GetProperty("url").GetString()
                : null;
            var latest = modElement.TryGetProperty("latestFilesIndexes", out var lfi) ? lfi.EnumerateArray().ToList() : [];
            return new ContentProject(Source, id, slug, await _textHelper.Clean(modElement.GetProperty("name").GetString(), 100),
                modElement.TryGetProperty("authors", out var authors) && authors.GetArrayLength() > 0 ? await _textHelper.Clean(authors[0].GetProperty("name").GetString(), 60) : "",
                await _textHelper.Clean(modElement.TryGetProperty("summary", out var sum) ? sum.GetString() : "", 400),
                await _urlHelper.SafeUrl(logo), await _urlHelper.SafeUrl(screenshots),
                modElement.TryGetProperty("downloadCount", out var downloadCount) ? (long)downloadCount.GetDouble() : 0,
                modElement.TryGetProperty("categories", out var cats)
                    ? await cats.EnumerateArray().ToAsyncEnumerable().Select(async (JsonElement category, CancellationToken _) => await _textHelper.Slug(category.GetProperty("name").GetString() ?? "")).Take(4).ToListAsync()
                    : [],
                await latest.Where(latestFile => latestFile.TryGetProperty("modLoader", out var modLoader) && modLoader.ValueKind == JsonValueKind.Number).ToAsyncEnumerable()
                    .Select(async (JsonElement latestFile, CancellationToken _) => await loaderName(latestFile.GetProperty("modLoader").GetInt32())).Where(modLoaderName => modLoaderName.Length > 0).Distinct().ToListAsync(),
                latest.Select(latestFile => latestFile.GetProperty("gameVersion").GetString()!).Distinct().ToList(),
                modElement.TryGetProperty("dateModified", out var dateModified) ? dateModified.GetDateTimeOffset() : null,
                links.ValueKind == JsonValueKind.Object && links.TryGetProperty("websiteUrl", out var websiteUrl) && websiteUrl.GetString() is { } web
                    ? web
                    : $"https://www.curseforge.com/minecraft/mc-mods/{Uri.EscapeDataString(slug)}");
        }

        private async Task<ContentVersion> parseFile(JsonElement fileElement)
        {
            var modId = fileElement.GetProperty("modId").GetInt32().ToString();
            var fileId = fileElement.GetProperty("id").GetInt32().ToString();
            var hashes = fileElement.TryGetProperty("hashes", out var hashesElement) ? hashesElement.EnumerateArray().ToList() : [];
            var sha1 = hashes.FirstOrDefault(hash => hash.GetProperty("algo").GetInt32() == 1) is { ValueKind: JsonValueKind.Object } shadow
                ? shadow.GetProperty("value").GetString()
                : null;
            var gameVersions = fileElement.TryGetProperty("gameVersions", out var gameVersionsElement) ? gameVersionsElement.EnumerateArray().Select(gameVersionElement => gameVersionElement.GetString()!).ToList() : [];
            var loaders = gameVersions.Where(gameVersion => gameVersion is "Forge" or "Fabric" or "Quilt" or "NeoForge" or "Iris" or "OptiFine")
                .Select(gameVersion => gameVersion.ToLowerInvariant()).ToList();
            var url = fileElement.TryGetProperty("downloadUrl", out var downloadUrl) && downloadUrl.ValueKind == JsonValueKind.String ? downloadUrl.GetString()! : "";
            var otherDependencies = fileElement.TryGetProperty("dependencies", out var dependencies)
                ? dependencies.EnumerateArray().Select(dependencyElement => new ContentDependency(dependencyElement.GetProperty("modId").GetInt32().ToString(), null,
                    dependencyElement.GetProperty("relationType").GetInt32() switch
                    {
                        3 => DependencyKind.Required,
                        5 => DependencyKind.Incompatible,
                        1 => DependencyKind.Embedded,
                        _ => DependencyKind.Optional
                    })).ToList()
                : [];
            return new ContentVersion(Source, $"{modId}:{fileId}", modId, await _textHelper.Clean(fileElement.GetProperty("displayName").GetString(), 120),
                await _textHelper.Clean(fileElement.GetProperty("displayName").GetString(), 80),
                fileElement.TryGetProperty("releaseType", out var releaseType) ? releaseType.GetInt32() switch { 2 => "beta", 3 => "alpha", _ => "release" } : "release",
                fileElement.GetProperty("fileDate").GetDateTimeOffset(),
                gameVersions.Where(gameVersion => char.IsDigit(gameVersion[0])).ToList(), loaders,
                [new ContentFile(url, fileElement.GetProperty("fileName").GetString()!, sha1, null, fileElement.GetProperty("fileLength").GetInt64(), true)],
                otherDependencies);
        }

        private Task<string> requireNumeric(string id) =>
            Task.FromResult(id.Length is > 0 and < 12 && id.All(char.IsAsciiDigit) ? id : throw new AxoException("errors.invalidId"));

        public Task<uint> Fingerprint(ReadOnlySpan<byte> data)
        {
            var filtered = new List<byte>(data.Length);
            foreach (var dataByte in data)
            {
                if (dataByte is not (9 or 10 or 13 or 32))
                {
                    filtered.Add(dataByte);
                }
            }

            return Task.FromResult(murmur2(filtered.ToArray(), 1));
        }

        private uint murmur2(byte[] data, uint seed)
        {
            const uint murmurMultiplier = 0x5bd1e995;
            const int murmurShift = 24;
            var length = data.Length;
            var hash = seed ^ (uint)length;
            var offset = 0;
            while (length >= 4)
            {
                var block = (uint)(data[offset] | data[offset + 1] << 8 | data[offset + 2] << 16 | data[offset + 3] << 24);
                block *= murmurMultiplier;
                block ^= block >> murmurShift;
                block *= murmurMultiplier;
                hash *= murmurMultiplier;
                hash ^= block;
                offset += 4;
                length -= 4;
            }
            switch (length)
            {
                case 3:
                    hash ^= (uint)data[offset + 2] << 16;
                    goto case 2;
                case 2:
                    hash ^= (uint)data[offset + 1] << 8;
                    goto case 1;
                case 1:
                    hash ^= data[offset];
                    hash *= murmurMultiplier;
                    break;
            }
            hash ^= hash >> 13;
            hash *= murmurMultiplier;
            hash ^= hash >> 15;
            return hash;
        }
    }
}
