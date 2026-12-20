using AxoClient.Common;
using AxoClient.DataModel.Servers;

namespace AxoClient.Servers.Contract
{
    // Misst laufende Server und hält den Verlauf der letzten Stunde bereit.
    public interface IServerPerformance
    {
        void Watch(LocalServer server, RunningProcess running, Func<int> players);

        IReadOnlyList<ServerSample> History(string id);
    }
}
