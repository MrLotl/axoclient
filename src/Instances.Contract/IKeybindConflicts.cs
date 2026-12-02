using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    /// <summary>Tastenkonflikte einer Instanz: mehrere Aktionen (Minecraft und Mods) auf derselben Taste.</summary>
    public interface IKeybindConflicts
    {
        /// <summary>Konflikte aus dem Text einer options.txt.</summary>
        IReadOnlyList<KeyConflict> FindIn(string optionsText);

        /// <summary>Konflikte der Instanz (leer, solange das Spiel dort noch nie lief).</summary>
        IReadOnlyList<KeyConflict> Find(string instanceId);

        /// <summary>Belegungen ändern; nur bei geschlossenem Spiel (Minecraft schreibt options.txt beim Beenden neu).</summary>
        Task Resolve(string instanceId, IReadOnlyList<KeyChange> changes, CancellationToken cancellationToken);
    }
}
