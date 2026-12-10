using AxoClient.DataModel.Content;
using AxoClient.DataModel.Launch;

namespace AxoClient.Launch.Contract
{
    public interface ICrashAnalyzer
    {
        CrashRuleSet LoadEmbeddedRules();

        IReadOnlyList<CrashRule> Rules { get; }

        Task<CrashAnalysis> Analyze(CrashInput input, ContentDocument? content, bool server = false);

        Task<(string? CrashText, string? CrashFile, string? HsErr)> CollectFiles(string gameDirectory, DateTimeOffset since);
    }
}
