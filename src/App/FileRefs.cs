using System.Collections.Concurrent;
using AxoClient.Common;

namespace AxoClient.App
{
    public sealed class FileRefs
    {
        private readonly AppPaths _paths;
        private readonly ITextHelper _textHelper;
        private readonly IPathGuard _pathGuard;
        private const long MaxUploadBytes = 200L * 1024 * 1024;
        private readonly ConcurrentDictionary<string, string> _refs = new();

        public FileRefs(AppPaths paths, ITextHelper textHelper, IPathGuard pathGuard)
        {
            _paths = paths;
            _textHelper = textHelper;
            _pathGuard = pathGuard;
        }

        public Task<string> Add(string path)
        {
            var id = Guid.NewGuid().ToString("N")[..16];
            _refs[id] = path;
            return Task.FromResult(id);
        }

        public Task<string> Resolve(string? id) =>
            Task.FromResult(id != null && _refs.TryGetValue(id, out var path) ? path : throw new AxoException("errors.fileRefInvalid"));

        public async Task<string> NameOf(string id) => Path.GetFileName(await Resolve(id));

        public async Task<string> Upload(string name, string base64, CancellationToken cancellationToken)
        {
            var clean = await _textHelper.Clean(Path.GetFileName(name), 120);
            if (!_pathGuard.IsSafeFileName(clean))
            {
                throw new AxoException("errors.invalidFileName");
            }

            if (base64.Length > MaxUploadBytes * 4 / 3 + 4)
            {
                throw new AxoException("errors.fileTooLarge");
            }

            var directory = Path.Combine(_paths.Tmp, "uploads", Guid.NewGuid().ToString("N")[..12]);
            Directory.CreateDirectory(directory);
            var target = Path.Combine(directory, clean);
            await File.WriteAllBytesAsync(target, Convert.FromBase64String(base64), cancellationToken);
            return await Add(target);
        }

        public Task CleanUploads()
        {
            var directory = Path.Combine(_paths.Tmp, "uploads");
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (IOException)
            {
            }

            return Task.CompletedTask;
        }
    }
}
