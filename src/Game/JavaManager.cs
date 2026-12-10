using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Game;
using AxoClient.Game.Contract;

namespace AxoClient.Game
{
    public sealed partial class JavaManager : IJavaManager
    {
        private readonly AppPaths _paths;
        private readonly IGameVersionHelper _gameVersionHelper;
        private readonly string[] _vendors = ["Java", "Eclipse Adoptium", "Zulu", "Microsoft", "Amazon Corretto", "BellSoft"];

        public JavaManager(AppPaths paths, IGameVersionHelper gameVersionHelper)
        {
            _paths = paths;
            _gameVersionHelper = gameVersionHelper;
        }

        public async Task<int> RequiredMajor(string versionId) => await readRequiredMajor(versionId, 0) ?? await _gameVersionHelper.RequiredJava(versionId);

        private async Task<int?> readRequiredMajor(string versionId, int depth)
        {
            if (depth > 4 || !await _gameVersionHelper.IsSafeVersion(versionId))
            {
                return null;
            }

            var file = Path.Combine(_paths.Versions, versionId, versionId + ".json");
            if (!File.Exists(file))
            {
                return null;
            }

            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                if (document.RootElement.TryGetProperty("javaVersion", out var java)
                    && java.TryGetProperty("majorVersion", out var major) && major.TryGetInt32(out var value))
                {
                    return value;
                }

                if (document.RootElement.TryGetProperty("inheritsFrom", out var parent) && parent.GetString() is { } parentId)
                {
                    return await readRequiredMajor(parentId, depth + 1);
                }
            }
            catch (Exception exception) when (exception is JsonException or IOException)
            {
            }
            return null;
        }

        public async Task<IReadOnlyList<JavaRuntime>> FindAll(CancellationToken cancellationToken = default)
        {
            var candidates = new List<(string Path, string Source)>();
            if (Directory.Exists(_paths.Java))
            {
                candidates.AddRange(Directory.EnumerateFiles(_paths.Java, "javaw.exe", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    MaxRecursionDepth = 6,
                    IgnoreInaccessible = true
                }).Select(file => (file, "bundled")));
            }

            if (Environment.GetEnvironmentVariable("JAVA_HOME") is { Length: > 0 } home)
            {
                candidates.Add((Path.Combine(home, "bin", "javaw.exe"), "javaHome"));
            }

            foreach (var root in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                     }.Where(programFolder => programFolder.Length > 0).Distinct())
            {
                foreach (var vendor in _vendors)
                {
                    var directory = Path.Combine(root, vendor);
                    if (!Directory.Exists(directory))
                    {
                        continue;
                    }

                    try
                    {
                        candidates.AddRange(Directory.EnumerateDirectories(directory)
                            .Select(javaDirectory => Path.Combine(javaDirectory, "bin", "javaw.exe"))
                            .Where(File.Exists)
                            .Select(javawPath => (javawPath, "system")));
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }

            var found = new List<JavaRuntime>();
            foreach (var (path, source) in candidates.DistinctBy(candidate => candidate.Path.ToLowerInvariant()))
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                found.Add(new JavaRuntime(path, await ReadMajor(path, cancellationToken) ?? 0, source));
            }
            return found;
        }

        public async Task<int?> ReadMajor(string javawPath, CancellationToken cancellationToken = default)
        {
            var exePath = Path.Combine(Path.GetDirectoryName(javawPath) ?? "", "java.exe");
            if (!File.Exists(exePath))
            {
                exePath = javawPath;
            }

            if (!File.Exists(exePath))
            {
                return null;
            }

            try
            {
                using var process = Process.Start(new ProcessStartInfo(exePath, "-version")
                {
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (process == null)
                {
                    return null;
                }

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(6));
                var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                return await ParseMajor(await stderr + await stdout);
            }
            catch (Exception exception) when (exception is OperationCanceledException or System.ComponentModel.Win32Exception or IOException)
            {
                return null;
            }
        }

        internal Task<int?> ParseMajor(string versionOutput)
        {
            var match = versionLine().Match(versionOutput);
            if (!match.Success)
            {
                return Task.FromResult<int?>(null);
            }

            var first = int.Parse(match.Groups[1].Value);
            return Task.FromResult<int?>(first == 1 && match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : first);
        }

        public Task<bool> IsCompatible(int javaMajor, int required) =>
            Task.FromResult(required <= 8 ? javaMajor == 8 : javaMajor >= required);

        [GeneratedRegex(@"version ""(\d+)(?:\.(\d+))?")]
        private partial Regex versionLine();
    }
}
