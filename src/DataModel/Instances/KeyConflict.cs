namespace AxoClient.DataModel.Instances
{
    public sealed record KeyConflict(string Key, IReadOnlyList<KeyBindingEntry> Bindings);
}
