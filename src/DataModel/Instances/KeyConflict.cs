namespace AxoClient.DataModel.Instances
{
    /// <summary>Mehrere Aktionen auf derselben Taste (<c>Key</c> wie in options.txt, z. B. <c>key.keyboard.r</c>).</summary>
    public sealed record KeyConflict(string Key, IReadOnlyList<KeyBindingEntry> Bindings);
}
