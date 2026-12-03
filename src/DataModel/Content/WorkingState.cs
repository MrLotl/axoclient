using AxoClient.Common;

namespace AxoClient.DataModel.Content
{
    /// <summary>
    /// <c>instances/&lt;id&gt;/working/state.json</c> (bzw. <c>undo.json</c>): Mods einer Instanz, mit denen zuletzt
    /// ohne Absturz gespielt wurde. Die Jars liegen nach SHA-1 in <c>working/files/</c>, die Config in <c>config.zip</c>.
    /// </summary>
    public sealed class WorkingState : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public DateTimeOffset SavedAt { get; set; }
        public List<ContentEntry> Mods { get; set; } = [];
        public bool HasConfig { get; set; }
    }
}
