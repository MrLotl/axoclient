namespace AxoClient.DataModel.Instances
{
    /// <summary>
    /// Eine Tastenbelegung aus options.txt: <c>Option</c> ist der Schlüssel (<c>key_key.jump</c>), <c>Action</c> die Aktion
    /// (<c>key.jump</c>), <c>Owner</c> Minecraft (<c>minecraft</c>) oder die Mod (aus der Aktion abgeleitet).
    /// </summary>
    public sealed record KeyBindingEntry(string Option, string Action, string Owner);
}
