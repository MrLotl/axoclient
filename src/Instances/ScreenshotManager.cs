using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
    public sealed class ScreenshotManager : IScreenshotManager
    {
        private readonly AppPaths _paths;
        private readonly ITextHelper _textHelper;
        private readonly IPathGuard _pathGuard;
        private readonly IImageFormats _imageFormats;
        private readonly IInstanceManager _instances;
        private readonly IJsonHelper _jsonHelper;
        private const int MaxReceivedBytes = 4 * 1024 * 1024;

        public ScreenshotManager(AppPaths paths, ITextHelper textHelper, IPathGuard pathGuard, IImageFormats imageFormats, IInstanceManager instances,
            IJsonHelper jsonHelper)
        {
            _jsonHelper = jsonHelper;
            _instances = instances;
            _paths = paths;
            _textHelper = textHelper;
            _pathGuard = pathGuard;
            _imageFormats = imageFormats;
        }

        public string FriendsId => "friends";

        private string getDirectory(string id) => id == FriendsId
            ? _paths.ReceivedScreenshots
            : Path.Combine(_paths.GameDirectory(_textHelper.RequireId(id)), "screenshots");

        public async Task<IReadOnlyList<ScreenshotInfo>> All(CancellationToken cancellationToken)
        {
            var instances = await _instances.List(cancellationToken);
            return await Task.Run(async () => (await instances.ToAsyncEnumerable()
                .SelectMany<InstanceSummary, ScreenshotInfo>(async (InstanceSummary instance, CancellationToken _) => (await List(instance.Id)).Select(shot => shot with { InstanceId = instance.Id, InstanceName = instance.Name })).ToListAsync())
                .Concat(await List(FriendsId))
                .OrderByDescending(shot => shot.TakenAt)
                .ToList(), cancellationToken);
        }

        public async Task<IReadOnlyList<ScreenshotInfo>> List(string instanceId)
        {
            var directory = getDirectory(instanceId);
            if (!Directory.Exists(directory))
            {
                return [];
            }

            return await new DirectoryInfo(directory).EnumerateFiles()
                .Where(file => file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
                            || file.Extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(file => file.LastWriteTimeUtc).ToAsyncEnumerable()
                .Select(async (FileInfo file, CancellationToken _) =>
                {
                    (int, int)? size = null;
                    try
                    {
                        var header = new byte[24];
                        using (var stream = file.OpenRead())
                        {
                            stream.ReadExactly(header);
                        }

                        size = await _imageFormats.PngSize(header);
                    }
                    catch (Exception exception) when (exception is IOException or EndOfStreamException)
                    {
                    }
                    var info = new ScreenshotInfo(file.Name, file.LastWriteTime, file.Length,
                        $"/axo/screenshot/{instanceId}/{Uri.EscapeDataString(file.Name)}?v={file.LastWriteTimeUtc.Ticks % 1_000_000_007}",
                        size?.Item1, size?.Item2);
                    return instanceId == FriendsId && await readMeta(file.FullName) is { } meta
                        ? info with
                        {
                            InstanceId = FriendsId,
                            InstanceName = meta.InstanceName ?? "",
                            FromUuid = meta.FromUuid,
                            FromName = meta.FromName,
                            TakenAt = meta.TakenAt
                        }
                        : info with { InstanceId = instanceId };
                })
                .ToListAsync();
        }

        public string? PathOf(string instanceId, string file) =>
            _textHelper.IsValidId(instanceId) && _pathGuard.IsSafeFileName(file) && _pathGuard.SafeCombine(getDirectory(instanceId), file) is { } screenshotPath
                                       && File.Exists(screenshotPath)
                ? screenshotPath
                : null;

        public async Task Rename(string instanceId, string file, string newName)
        {
            var source = PathOf(instanceId, file) ?? throw new AxoException("errors.notFound");
            var clean = await _textHelper.Clean(newName, 100);
            var extension = Path.GetExtension(file);
            if (!clean.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                clean += extension;
            }

            if (!_pathGuard.IsSafeFileName(clean))
            {
                throw new AxoException("errors.invalidFileName");
            }

            var target = await _pathGuard.Combine(getDirectory(instanceId), clean);
            if (File.Exists(target))
            {
                throw new AxoException("errors.fileExists");
            }

            File.Move(source, target);
            if (File.Exists(source + ".json"))
            {
                File.Move(source + ".json", target + ".json", overwrite: true);
            }
        }

        public Task Delete(string instanceId, string file)
        {
            var path = PathOf(instanceId, file) ?? throw new AxoException("errors.notFound");
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            File.Delete(path + ".json");
            return Task.CompletedTask;
        }

        public async Task<ScreenshotInfo> SaveReceived(byte[] image, string fileName, ReceivedScreenshot meta, CancellationToken cancellationToken)
        {
            if (image.Length > MaxReceivedBytes || !await _imageFormats.IsPngOrJpeg(image))
            {
                throw new AxoException("inbox.invalid");
            }

            var extension = _imageFormats.IsPng(image) ? ".png" : ".jpg";
            var stem = await _textHelper.Clean(Path.GetFileNameWithoutExtension(fileName), 80);
            if (stem.Length == 0 || !_pathGuard.IsSafeFileName(stem + extension))
            {
                stem = meta.TakenAt.ToLocalTime().ToString("yyyy-MM-dd_HH.mm.ss");
            }

            var directory = Directory.CreateDirectory(_paths.ReceivedScreenshots).FullName;
            var name = $"{stem}{extension}";
            for (var attempt = 2; File.Exists(Path.Combine(directory, name)); attempt++)
            {
                name = $"{stem} ({attempt}){extension}";
            }

            var path = await _pathGuard.Combine(directory, name);
            await File.WriteAllBytesAsync(path, image, cancellationToken);
            await File.WriteAllTextAsync(path + ".json", JsonSerializer.Serialize(meta, _jsonHelper.Options), cancellationToken);
            return (await List(FriendsId)).First(shot => shot.File == name);
        }

        private Task<ReceivedScreenshot?> readMeta(string imagePath)
        {
            try
            {
                return Task.FromResult(File.Exists(imagePath + ".json")
                    ? JsonSerializer.Deserialize<ReceivedScreenshot>(File.ReadAllText(imagePath + ".json"), _jsonHelper.Options)
                    : null);
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                return Task.FromResult<ReceivedScreenshot?>(null);
            }
        }
    }
}
