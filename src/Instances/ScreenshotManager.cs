using System.Text.Json;
using AxoClient.Common;
using AxoClient.DataModel.Instances;
using AxoClient.Instances.Contract;

namespace AxoClient.Instances
{
    /// <summary>Screenshots aller Instanzen: auflisten, umbenennen, löschen.</summary>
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

        /// <summary>Echte Instanz-IDs enden immer auf "-xxxx" (bzw. sind nur vier Hexziffern); "friends" kommt nie vor.</summary>
        public string FriendsId => "friends";

        private string getDirectory(string id) => id == FriendsId
            ? _paths.ReceivedScreenshots
            : Path.Combine(_paths.GameDirectory(_textHelper.RequireId(id)), "screenshots");

        public async Task<IReadOnlyList<ScreenshotInfo>> All(CancellationToken cancellationToken)
        {
            var instances = await _instances.List(cancellationToken);
            return await Task.Run(() => instances
                .SelectMany(instance => List(instance.Id).Select(shot => shot with { InstanceId = instance.Id, InstanceName = instance.Name }))
                .Concat(List(FriendsId))
                .OrderByDescending(shot => shot.TakenAt)
                .ToList(), cancellationToken);
        }

        public IReadOnlyList<ScreenshotInfo> List(string instanceId)
        {
            var directory = getDirectory(instanceId);
            if (!Directory.Exists(directory))
            {
                return [];
            }

            return new DirectoryInfo(directory).EnumerateFiles()
                .Where(file => file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
                            || file.Extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .Select(file =>
                {
                    (int, int)? size = null;
                    try
                    {
                        var header = new byte[24];
                        using (var stream = file.OpenRead())
                        {
                            stream.ReadExactly(header);
                        }

                        size = _imageFormats.PngSize(header);
                    }
                    catch (Exception exception) when (exception is IOException or EndOfStreamException)
                    {
                    }
                    var info = new ScreenshotInfo(file.Name, file.LastWriteTime, file.Length,
                        $"/axo/screenshot/{instanceId}/{Uri.EscapeDataString(file.Name)}?v={file.LastWriteTimeUtc.Ticks % 1_000_000_007}",
                        size?.Item1, size?.Item2);
                    return instanceId == FriendsId && readMeta(file.FullName) is { } meta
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
                .ToList();
        }

        public string? PathOf(string instanceId, string file) =>
            _textHelper.IsValidId(instanceId) && _pathGuard.IsSafeFileName(file) && _pathGuard.SafeCombine(getDirectory(instanceId), file) is { } screenshotPath
                                       && File.Exists(screenshotPath)
                ? screenshotPath
                : null;

        public void Rename(string instanceId, string file, string newName)
        {
            var source = PathOf(instanceId, file) ?? throw new AxoException("errors.notFound");
            var clean = _textHelper.Clean(newName, 100);
            var extension = Path.GetExtension(file);
            if (!clean.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                clean += extension;
            }

            if (!_pathGuard.IsSafeFileName(clean))
            {
                throw new AxoException("errors.invalidFileName");
            }

            var target = _pathGuard.Combine(getDirectory(instanceId), clean);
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

        public void Delete(string instanceId, string file)
        {
            var path = PathOf(instanceId, file) ?? throw new AxoException("errors.notFound");
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            File.Delete(path + ".json");
        }

        public async Task<ScreenshotInfo> SaveReceived(byte[] image, string fileName, ReceivedScreenshot meta, CancellationToken cancellationToken)
        {
            if (image.Length > MaxReceivedBytes || !_imageFormats.IsPngOrJpeg(image))
            {
                throw new AxoException("inbox.invalid");
            }

            var extension = _imageFormats.IsPng(image) ? ".png" : ".jpg";
            var stem = _textHelper.Clean(Path.GetFileNameWithoutExtension(fileName), 80);
            if (stem.Length == 0 || !_pathGuard.IsSafeFileName(stem + extension))
            {
                stem = meta.TakenAt.ToLocalTime().ToString("yyyy-MM-dd_HH.mm.ss");
            }

            var directory = Directory.CreateDirectory(_paths.ReceivedScreenshots).FullName;
            // Gleiche Namen von verschiedenen Freunden nicht überschreiben
            var name = $"{stem}{extension}";
            for (var attempt = 2; File.Exists(Path.Combine(directory, name)); attempt++)
            {
                name = $"{stem} ({attempt}){extension}";
            }

            var path = _pathGuard.Combine(directory, name);
            await File.WriteAllBytesAsync(path, image, cancellationToken);
            await File.WriteAllTextAsync(path + ".json", JsonSerializer.Serialize(meta, _jsonHelper.Options), cancellationToken);
            return List(FriendsId).First(shot => shot.File == name);
        }

        private ReceivedScreenshot? readMeta(string imagePath)
        {
            try
            {
                return File.Exists(imagePath + ".json")
                    ? JsonSerializer.Deserialize<ReceivedScreenshot>(File.ReadAllText(imagePath + ".json"), _jsonHelper.Options)
                    : null;
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
