using AxoClient.Common;
using AxoClient.DataModel.Content;
using AxoClient.DataModel.Social;

namespace AxoClient.Social.Contract
{
    /// <summary>
    /// Rezept einer Instanz: Version, Loader und Inhalte als IDs von Modrinth bzw. CurseForge. Der Empfänger lädt selbst und
    /// prüft die Hashes. Nie Dateien, Pfade oder Java-Argumente.
    /// </summary>
    public interface IInstanceRecipes
    {
        Task<InstanceRecipe> Build(string instanceId, bool includeServers, bool includeOptions, bool includeModLock, CancellationToken cancellationToken);

        /// <summary>Neue Instanz aus einem Rezept; Inhalte, die sich nicht laden lassen, werden übersprungen.</summary>
        Task<string> Create(InstanceRecipe recipe, JobContext job);

        /// <summary>
        /// Bestehende Instanz auf das Rezept bringen: Version und Loader, neue und geänderte Inhalte, und was aus
        /// <paramref name="previousItems"/> nicht mehr dabei ist, fällt weg. Eigene Inhalte bleiben.
        /// </summary>
        Task Apply(string instanceId, InstanceRecipe recipe, IReadOnlyCollection<string> previousItems, JobContext job);

        /// <summary>Schlüssel der Inhalte (<c>typ:projekt</c>).</summary>
        IReadOnlyList<string> ItemKeys(InstanceRecipe recipe);

        string Serialize(InstanceRecipe recipe);

        InstanceRecipe Parse(string json);

        ContentType ParseType(string type);

        string RequireSource(string source);
    }
}
