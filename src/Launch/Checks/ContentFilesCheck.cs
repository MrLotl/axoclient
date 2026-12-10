using AxoClient.Common;
using AxoClient.Content.Contract;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Checks
{
    public sealed class ContentFilesCheck : LaunchCheck
    {
        private readonly IContentProviders _providers;
        private readonly IDownloadManager _downloads;
        private readonly IContentManager _content;
        private readonly ITextHelper _textHelper;
        private readonly IPathGuard _pathGuard;
        private readonly IContentFolders _contentFolders;

        public ContentFilesCheck(
            IContentProviders providers,
            IDownloadManager downloads,
            IContentManager content,
            ITextHelper textHelper,
            IPathGuard pathGuard,
            IContentFolders contentFolders)
        {
            _providers = providers;
            _downloads = downloads;
            _content = content;
            _textHelper = textHelper;
            _pathGuard = pathGuard;
            _contentFolders = contentFolders;
        }

        public override string Id => "contentFiles";
        public override LaunchPhase Phase => LaunchPhase.Content;

        public override async Task<IReadOnlyList<CheckResult>> Run(LaunchContext context, CancellationToken cancellationToken)
        {
            var results = new List<CheckResult>();
            var redownload = new List<(ContentType Type, ContentEntry Entry)>();
            foreach (var type in Enum.GetValues<ContentType>())
            {
                foreach (var entry in await context.Content.ListOf(type))
                {
                    if (entry.Source == ContentSource.AxoClient)
                    {
                        continue;
                    }

                    var path = Path.Combine(context.GameDir, await _contentFolders.Of(type), entry.DiskName);
                    if (!File.Exists(path))
                    {
                        if (Directory.Exists(Path.Combine(context.GameDir, await _contentFolders.Of(type), entry.File)))
                        {
                            continue;
                        }

                        if (await hasSource(entry))
                        {
                            redownload.Add((type, entry));
                        }

                        continue;
                    }
                    var file = new FileInfo(path);
                    var changed = file.Length != entry.Size || entry.Modified != file.LastWriteTimeUtc;
                    if (!changed)
                    {
                        continue;
                    }

                    if (!context.Settings.Game.CheckModsOnLaunch && file.Length == entry.Size)
                    {
                        continue;
                    }

                    string sha1;
                    using (var stream = file.OpenRead())
                    {
                        sha1 = await _textHelper.Sha1Hex(stream);
                    }

                    if (entry.Hashes.Sha1 == null || sha1.Equals(entry.Hashes.Sha1, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (await hasSource(entry))
                    {
                        redownload.Add((type, entry));
                    }
                    else if (type == ContentType.Mod && entry.Enabled)
                    {
                        results.Add(new CheckResult(Id, Severity.Warning, new TextRef("pipeline.content.localChanged", ("name", entry.Name)),
                        [await DisableAction(_content, type, entry.File)], Key: $"hash:{entry.File}@{sha1[..8]}"));
                    }
                }
            }

            if (redownload.Count > 0)
            {
                results.Add(new CheckResult(Id, Severity.AutoFix, new TextRef("pipeline.content.redownload", ("count", redownload.Count)),
                    [new CheckAction("redownload", new TextRef("pipeline.action.redownload"), (launchContext, job) => redownloadFiles(launchContext, redownload, job), true)]));
            }

            return results.Count == 0 ? [await Ok()] : results;
        }

        private Task<bool> hasSource(ContentEntry entry) =>
            Task.FromResult(entry.Source is ContentSource.Modrinth or ContentSource.CurseForge && entry.VersionId != null);

        private async Task redownloadFiles(LaunchContext context, List<(ContentType Type, ContentEntry Entry)> items, JobContext job)
        {
            var requests = new List<DownloadRequest>();
            foreach (var (type, entry) in items)
            {
                var version = await (await _providers.Get(entry.Source)).GetVersion(entry.VersionId!, job.Token);
                var file = version?.Files.FirstOrDefault(candidateFile => candidateFile.FileName == entry.File) ?? version?.PrimaryFile;
                if (file == null || string.IsNullOrEmpty(file.Url))
                {
                    throw new AxoException("pipeline.content.redownloadFailed", new() { ["name"] = entry.Name });
                }

                requests.Add(new DownloadRequest(file.Url, await _pathGuard.Combine(Path.Combine(context.GameDir, await _contentFolders.Of(type)), entry.DiskName),
                    file.Sha1, file.Sha512));
            }
            await job.Status("pipeline.content.downloading");
            await _downloads.DownloadAll(requests, await job.Range(0, 1), job.Token);
        }
    }
}
