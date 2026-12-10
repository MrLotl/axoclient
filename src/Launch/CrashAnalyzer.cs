using System.Text.Json;
using System.Text.RegularExpressions;
using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Launch;
using AxoClient.Launch.Contract;

namespace AxoClient.Launch
{
    public sealed partial class CrashAnalyzer : ICrashAnalyzer
    {
        private readonly IJsonHelper _jsonHelper;
        private const int MaxText = 600_000;
        private readonly IReadOnlyList<(CrashRule Rule, Regex[] Patterns)> _rules;

        public CrashAnalyzer(IJsonHelper jsonHelper)
            : this(jsonHelper, null)
        {
        }

        public CrashAnalyzer(IJsonHelper jsonHelper, CrashRuleSet? rules)
        {
            _jsonHelper = jsonHelper;
            rules ??= LoadEmbeddedRules();
            _rules = rules.Rules.Select(rule => (rule, rule.Match.Select(patternText =>
                new Regex(patternText, RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1))).ToArray())).ToList();
        }

        public CrashRuleSet LoadEmbeddedRules()
        {
            using var stream = typeof(CrashAnalyzer).Assembly.GetManifestResourceStream("crash-rules.json")
                               ?? throw new InvalidOperationException("crash-rules.json fehlt");
            return JsonSerializer.Deserialize<CrashRuleSet>(stream, _jsonHelper.Options)!;
        }

        public IReadOnlyList<CrashRule> Rules => _rules.Select(rule => rule.Rule).ToList();

        public async Task<CrashAnalysis> Analyze(CrashInput input, ContentDocument? content, bool server = false)
        {
            var sources = new Dictionary<string, string>
            {
                ["crash"] = await trim(input.CrashReport),
                ["hserr"] = await trim(input.HsErr),
                ["log"] = await trim(input.LogTail)
            };
            var mods = content?.Mods.Where(entry => entry.Enabled && entry.Source != ContentSource.AxoClient).ToList() ?? [];

            foreach (var (rule, patterns) in _rules.Where(rule => rule.Rule.Server == server))
            {
                var where = rule.In.Count > 0 ? rule.In : ["crash", "hserr", "log"];
                foreach (var source in where)
                {
                    var text = sources.GetValueOrDefault(source, "");
                    if (text.Length == 0)
                    {
                        continue;
                    }

                    Match? match = null;
                    try
                    {
                        match = patterns.Select(pattern => pattern.Match(text)).FirstOrDefault(candidate => candidate.Success);
                    }
                    catch (RegexMatchTimeoutException)
                    {
                    }
                    if (match == null)
                    {
                        continue;
                    }

                    var allText = string.Join('\n', sources.Values);
                    var package = match.Groups["package"] is { Success: true } packageGroup ? packageGroup.Value : null;
                    var suspects = rule.FindMod switch
                    {
                        "library" => await FindByLibrary(package, mods),
                        "mixin" => await FindByMixin(allText, mods),
                        "fabricResolution" => await FindByResolution(allText, mods),
                        "stacktrace" => await FindByStacktrace(allText, mods),
                        "forgeDependency" => await FindByForgeDependency(allText, mods),
                        _ => []
                    };
                    var file = match.Groups["file"] is { Success: true } fileGroup ? fileGroup.Value : null;
                    if (suspects.Count == 0 && file != null && mods.FirstOrDefault(mod => mod.File.Equals(file, StringComparison.OrdinalIgnoreCase)) is { } byFile)
                    {
                        suspects = [new CrashSuspect(byFile.File, byFile.Name)];
                    }
                    if (suspects.Count == 0)
                    {
                        suspects = await FindForgeSuspects(sources["crash"], mods);
                    }
                    var cause = rule.FindMod switch
                    {
                        "mixin" when suspects.Count >= 2 => new TextRef("crash.cause.mixinConflict", ("mod", suspects[0].Name), ("other", suspects[1].Name)),
                        "library" when suspects.Count >= 2 => new TextRef("crash.cause.libraryClash", ("mod", suspects[0].Name), ("other", suspects[1].Name)),
                        _ => new TextRef(rule.Cause, ("file", file), ("mod", suspects.FirstOrDefault()?.Name), ("package", package))
                    };
                    suspects = await markRollback(suspects, mods);
                    return new CrashAnalysis(true, cause,
                        rule.Id, await withRollback(rule.Actions, suspects), suspects, [], file, input.CrashReportFile, input.ExitCode);
                }
            }

            var recent = await markRollback(mods.OrderByDescending(mod => mod.AddedAt).Take(3).Select(mod => new CrashSuspect(mod.File, mod.Name)).ToList(), mods);
            var stack = await markRollback(await FindByStacktrace(string.Join('\n', sources.Values), mods), mods);
            return new CrashAnalysis(false, new TextRef("crash.cause.unknown"), null,
                await withRollback(mods.Count > 0 ? ["checkMods"] : [], stack.Count > 0 ? stack : recent), stack, recent,
                null, input.CrashReportFile, input.ExitCode);
        }

        private Task<List<CrashSuspect>> markRollback(List<CrashSuspect> suspects, List<ContentEntry> mods) =>
            Task.FromResult(suspects.Select(suspect => suspect with { CanRollback = mods.Any(mod => mod.File == suspect.File && mod.Previous != null) }).ToList());

        private Task<IReadOnlyList<string>> withRollback(IReadOnlyList<string> actions, List<CrashSuspect> suspects) =>
            Task.FromResult(suspects.Any(suspect => suspect.CanRollback) && !actions.Contains("rollbackMod") ? ["rollbackMod", .. actions] : actions);

        internal Task<List<CrashSuspect>> FindByStacktrace(string text, List<ContentEntry> mods)
        {
            var frames = Regex.Matches(text, @"at ([a-zA-Z_][\w$]*(?:\.[a-zA-Z_][\w$]*){2,})\.").Select(match => match.Groups[1].Value)
                .Where(frame => !frame.StartsWith("java.") && !frame.StartsWith("jdk.") && !frame.StartsWith("sun.") && !frame.StartsWith("net.minecraft.")
                            && !frame.StartsWith("com.mojang.") && !frame.StartsWith("net.fabricmc.loader") && !frame.StartsWith("org.spongepowered")
                            && !frame.StartsWith("cpw.mods") && !frame.StartsWith("net.neoforged.fml") && !frame.StartsWith("net.minecraftforge.fml"))
                .Take(60)
                .ToList();
            var hits = new List<CrashSuspect>();
            foreach (var frame in frames)
            {
                var mod = mods.FirstOrDefault(candidateMod => candidateMod.Meta?.Packages.Any(package => frame.StartsWith(package + ".", StringComparison.Ordinal)) == true);
                if (mod != null && hits.All(hit => hit.File != mod.File))
                {
                    hits.Add(new CrashSuspect(mod.File, mod.Name));
                }

                if (hits.Count >= 3)
                {
                    break;
                }
            }
            return Task.FromResult(hits);
        }

        internal async Task<List<CrashSuspect>> FindByMixin(string text, List<ContentEntry> mods)
        {
            var errorLines = text.Split('\n')
                .Where(part => !part.TrimStart().StartsWith("at ", StringComparison.Ordinal))
                .Where(part => mixinErrorLine().IsMatch(part))
                .ToList();
            var primary = new List<string>();
            var others = new List<string>();
            foreach (var line in errorLines)
            {
                foreach (Match match in Regex.Matches(line, @"Mixin apply for mod ([a-z0-9_]+(?:-[a-z0-9_]+)*) failed"))
                {
                    primary.Add(match.Groups[1].Value);
                }

                foreach (Match match in Regex.Matches(line, @"from mod ([a-z0-9_]+(?:-[a-z0-9_]+)*)"))
                {
                    others.Add(match.Groups[1].Value);
                }
            }

            var hits = new List<CrashSuspect>();
            Task Add(ContentEntry? mod)
            {
                if (mod != null && hits.All(hit => hit.File != mod.File))
                {
                    hits.Add(new CrashSuspect(mod.File, mod.Name));
                }

                return Task.CompletedTask;
            }
            Task<ContentEntry?> ById(string id) => Task.FromResult(mods.FirstOrDefault(mod => mod.Meta != null
                && (string.Equals(mod.Meta.ModId, id, StringComparison.OrdinalIgnoreCase) || mod.Meta.Provides.Contains(id, StringComparer.OrdinalIgnoreCase))));
            Task<ContentEntry?> ByConfig(string config) => Task.FromResult(mods.FirstOrDefault(mod => mod.Meta?.Mixins.Contains(config, StringComparer.OrdinalIgnoreCase) == true));
            Task<ContentEntry?> ByClass(string cls) => Task.FromResult(mods.FirstOrDefault(mod => mod.Meta?.Packages.Any(package => cls.StartsWith(package + ".", StringComparison.Ordinal)) == true));

            foreach (var id in primary)
            {
                await Add(await ById(id));
            }
            foreach (var line in errorLines)
            {
                foreach (Match match in Regex.Matches(line, @"Mixin \[([A-Za-z0-9_.\-]+\.mixins?\.json)"))
                {
                    await Add(await ByConfig(match.Groups[1].Value));
                }
            }
            foreach (var line in errorLines)
            {
                foreach (Match match in Regex.Matches(line, @"(?:merged by|already redirected by|conflicts? with) ([a-zA-Z_][\w$]*(?:\.[\w$]+){2,})"))
                {
                    await Add(await ByClass(match.Groups[1].Value) ?? await ByConfig(match.Groups[1].Value));
                }

                foreach (Match match in Regex.Matches(line, @"([A-Za-z0-9_.\-]+\.mixins?\.json)"))
                {
                    await Add(await ByConfig(match.Groups[1].Value));
                }
            }
            foreach (var id in others)
            {
                await Add(await ById(id));
            }

            return hits.Take(3).ToList();
        }

        [GeneratedRegex(@"FATAL|/ERROR|Mixin apply for mod|MixinApplyError|InvalidInjectionException|InvalidMixinException|@Redirect conflict|Caused by|cannot inject|merged by")]
        private partial Regex mixinErrorLine();

        internal Task<List<CrashSuspect>> FindByResolution(string text, List<ContentEntry> mods)
        {
            var ids = Regex.Matches(text, @"Mod '[^']+' \(([a-z0-9_\-]+)\)").Select(match => match.Groups[1].Value).ToHashSet();
            return Task.FromResult(mods.Where(mod => mod.Meta?.ModId != null && ids.Contains(mod.Meta.ModId)).Select(mod => new CrashSuspect(mod.File, mod.Name)).ToList());
        }

        internal Task<List<CrashSuspect>> FindByForgeDependency(string text, List<ContentEntry> mods)
        {
            var ids = Regex.Matches(text, @"Requested by: '([a-z0-9_\-]+)'").Select(match => match.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var names = Regex.Matches(text, @"Mod (.+?) requires ").Select(match => match.Groups[1].Value.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return Task.FromResult(mods.Where(mod => (mod.Meta?.ModId != null && ids.Contains(mod.Meta.ModId)) || names.Contains(mod.Name))
                .Select(mod => new CrashSuspect(mod.File, mod.Name)).Take(3).ToList());
        }

        internal Task<List<CrashSuspect>> FindByLibrary(string? package, List<ContentEntry> mods)
        {
            if (package == null)
            {
                return Task.FromResult<List<CrashSuspect>>([]);
            }

            return Task.FromResult(mods.Where(mod => mod.Meta?.Libraries.Values.Any(packages => packages.Contains(package, StringComparer.Ordinal)) == true)
                .OrderByDescending(mod => mod.AddedAt)
                .Select(mod => new CrashSuspect(mod.File, mod.Name))
                .Take(3)
                .ToList());
        }

        internal Task<List<CrashSuspect>> FindForgeSuspects(string crash, List<ContentEntry> mods)
        {
            var line = Regex.Match(crash, @"Suspected Mods?:\s*(.+)");
            if (!line.Success || line.Groups[1].Value.Contains("NONE"))
            {
                return Task.FromResult<List<CrashSuspect>>([]);
            }

            var ids = Regex.Matches(line.Groups[1].Value, @"\(([a-z0-9_\-]+)\)").Select(match => match.Groups[1].Value).ToHashSet();
            return Task.FromResult(mods.Where(mod => mod.Meta?.ModId != null && ids.Contains(mod.Meta.ModId)).Select(mod => new CrashSuspect(mod.File, mod.Name)).ToList());
        }

        private Task<string> trim(string? text) =>
            Task.FromResult(string.IsNullOrEmpty(text) ? "" : text.Length > MaxText ? text[^MaxText..] : text);

        public async Task<(string? CrashText, string? CrashFile, string? HsErr)> CollectFiles(string gameDirectory, DateTimeOffset since)
        {
            string? crashText = null, crashFile = null, hsErr = null;
            var reports = Path.Combine(gameDirectory, "crash-reports");
            if (Directory.Exists(reports))
            {
                var newest = new DirectoryInfo(reports).EnumerateFiles("crash-*.txt")
                    .Where(file => file.LastWriteTimeUtc >= since.UtcDateTime.AddSeconds(-5))
                    .OrderByDescending(file => file.LastWriteTimeUtc).FirstOrDefault();
                if (newest != null)
                {
                    crashFile = newest.Name;
                    crashText = await readLimited(newest.FullName);
                }
            }
            var crashLogFile = Directory.Exists(gameDirectory)
                ? new DirectoryInfo(gameDirectory).EnumerateFiles("hs_err_pid*.log")
                    .Where(file => file.LastWriteTimeUtc >= since.UtcDateTime.AddSeconds(-5))
                    .OrderByDescending(file => file.LastWriteTimeUtc).FirstOrDefault()
                : null;
            if (crashLogFile != null)
            {
                hsErr = await readLimited(crashLogFile.FullName);
            }

            return (crashText, crashFile, hsErr);
        }

        private async Task<string> readLimited(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (stream.Length > MaxText)
            {
                stream.Seek(-MaxText, SeekOrigin.End);
            }

            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync();
        }
    }
}
