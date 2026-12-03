using AxoClient.Common;
using AxoClient.DataModel.Content;

namespace AxoClient.Content.Contract
{
    /// <summary>Letzter funktionierender Stand einer Instanz (Mods und Config), um nach einem Absturz dorthin zurückzukehren.</summary>
    public interface IWorkingStates
    {
        /// <summary>Jetzigen Stand als funktionierend merken (nach einer Sitzung ohne Absturz).</summary>
        Task Save(string instanceId, CancellationToken cancellationToken = default);

        /// <summary>Unterschied zum gemerkten Stand, oder <c>null</c>, wenn es keinen gibt.</summary>
        Task<WorkingStateInfo?> Info(string instanceId, CancellationToken cancellationToken = default);

        /// <summary>Zum letzten funktionierenden Stand zurück. Der jetzige Stand bleibt zum Rückgängigmachen erhalten.</summary>
        Task Restore(string instanceId, JobContext job);

        /// <summary>Das letzte Wiederherstellen zurücknehmen.</summary>
        Task Undo(string instanceId, JobContext job);
    }
}
