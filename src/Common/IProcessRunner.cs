using System.Diagnostics;

namespace AxoClient.Common
{
    public interface IProcessRunner
    {
        event Action<RunningProcess>? Started;

        event Action<RunningProcess, int>? Exited;

        Task<RunningProcess> Start(string key, ProcessStartInfo processStartInfo);

        Task<RunningProcess?> Get(string key);

        Task<RunningProcess?> GetIncludingExited(string key);

        IReadOnlyList<RunningProcess> All { get; }

        bool AnyRunning(Func<string, bool>? filter = null);
    }
}
