namespace AxoClient.DataModel.Instances
{
    /// <summary>Neue Taste für eine Belegung (<c>Option</c> wie <c>key_key.jump</c>); <c>key.keyboard.unknown</c> = keine Taste.</summary>
    public sealed record KeyChange(string Option, string Key);
}
