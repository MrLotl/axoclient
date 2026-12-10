using AxoClient.DataModel.Settings;

namespace AxoClient.Instances.Contract
{
    public interface ISyncMerge
    {
        Task<string?> CategoryOf(string key);

        Task<bool> IsShared(string key, SyncSettings settings);

        Task<List<KeyValuePair<string, string>>> ParseOptions(string text);

        Task<string> ApplyOptions(string? instanceText, IReadOnlyDictionary<string, string> profile, string? profileVersion, SyncSettings settings);

        Task<bool> CaptureOptions(IReadOnlyDictionary<string, string> instance, IReadOnlyDictionary<string, string>? atStart,
            Dictionary<string, string> profile, SyncSettings settings);

        Task<List<(string Name, string Address)>> ApplyServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)> instance);

        Task<List<(string Name, string Address)>> CaptureServers(IReadOnlyList<(string Name, string Address)> profile,
            IReadOnlyList<(string Name, string Address)>? atStart, IReadOnlyList<(string Name, string Address)> instance);
    }
}
