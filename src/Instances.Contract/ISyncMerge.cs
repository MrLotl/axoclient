using AxoClient.DataModel.Settings;

namespace AxoClient.Instances.Contract
{
    public interface ISyncMerge
    {
        string? CategoryOf(string key);

        bool IsShared(string key, SyncSettings settings);

        List<KeyValuePair<string, string>> ParseOptions(string text);

        string ApplyOptions(string? instanceText, IReadOnlyDictionary<string, string> profile, string? profileVersion, SyncSettings settings);

        bool CaptureOptions(IReadOnlyDictionary<string, string> instance, IReadOnlyDictionary<string, string>? atStart,
            Dictionary<string, string> profile, SyncSettings settings);

        List<(string Name, string Address)> ApplyServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)> instance);

        List<(string Name, string Address)> CaptureServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)>? atStart, IReadOnlyList<(string Name, string Address)> instance);
    }
}
